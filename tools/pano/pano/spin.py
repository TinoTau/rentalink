"""车外 360：车主绕车走一圈拍的视频（浏览器已经按时间均匀抽好帧）→ 一组等角度的画面，租户拖动就像车在转台上转。

步骤：
1. 相邻两帧做特征匹配，画面移动量（匹配点水平位移的中位数）当作这一步转过的角度——走快走慢、中途停一下都不影响。
2. 找「回到起点」：后半段里和第一帧最像的一帧，当作走完一圈；起点前、终点后都不要。
3. 按累计角度均匀挑出 N 帧（默认 72，每 5° 一张）。
4. 防抖：相邻两张之间只看画面中间（车身）估计平移、缩放、倾斜，沿一圈平滑后修正，让车停在画面中间、大小不跳；四周统一裁掉一点。
5. 拖动方向：看画面四周（远处背景）往哪边走，决定往左拖还是往右拖是下一张，拖起来车身跟着手指转。

输出：<out>/full/NN.jpg（长边 1280）、<out>/small/NN.jpg（长边 640，手机先用），以及返回的结果字典。
"""
from __future__ import annotations

import math
from pathlib import Path

import cv2
import numpy as np

ANALYSIS_WIDTH = 480
FULL_EDGE = 1280
SMALL_EDGE = 640
MIN_CANDIDATES = 24
# 至少走了总移动量的这么多才可能是「回到起点」
LOOP_MIN_FRACTION = 0.6
# 回到起点的那一帧和第一帧至少要有这么多 RANSAC 内点，否则认为没有走完一圈
LOOP_MIN_INLIERS = 25
MAX_CROP = 0.12


def _orb():
    return cv2.ORB_create(nfeatures=1500, fastThreshold=12)


def _load(paths: list[Path]):
    frames = []
    for p in paths:
        image = cv2.imdecode(np.fromfile(str(p), dtype=np.uint8), cv2.IMREAD_COLOR)
        if image is None:
            raise ValueError(f'cannot read frame {p.name}')
        frames.append(image)
    return frames


def _small_gray(image):
    h, w = image.shape[:2]
    scale = ANALYSIS_WIDTH / w
    small = cv2.resize(image, (ANALYSIS_WIDTH, max(1, round(h * scale))), interpolation=cv2.INTER_AREA)
    gray = cv2.cvtColor(small, cv2.COLOR_BGR2GRAY)
    return cv2.equalizeHist(gray), scale


def _features(gray):
    keypoints, descriptors = _orb().detectAndCompute(gray, None)
    points = np.float32([k.pt for k in keypoints]) if keypoints else np.zeros((0, 2), np.float32)
    return points, descriptors


_matcher = cv2.BFMatcher(cv2.NORM_HAMMING)


def _match(a, b):
    """两帧之间可靠的匹配点（比值测试），返回 (pa, pb)。"""
    (pa, da), (pb, db) = a, b
    if da is None or db is None or len(da) < 8 or len(db) < 8:
        return np.zeros((0, 2), np.float32), np.zeros((0, 2), np.float32)
    pairs = _matcher.knnMatch(da, db, k=2)
    good = [m for m, *rest in pairs if rest and m.distance < 0.75 * rest[0].distance]
    if not good:
        return np.zeros((0, 2), np.float32), np.zeros((0, 2), np.float32)
    return np.float32([pa[m.queryIdx] for m in good]), np.float32([pb[m.trainIdx] for m in good])


def _inliers(a, b) -> int:
    pa, pb = _match(a, b)
    if len(pa) < 8:
        return 0
    _, mask = cv2.findHomography(pa, pb, cv2.RANSAC, 6.0)
    return int(mask.sum()) if mask is not None else 0


def _central(points, width, height, x=0.22, y=0.18):
    """画面中间（车身）的点。"""
    return ((points[:, 0] > width * x) & (points[:, 0] < width * (1 - x))
            & (points[:, 1] > height * y) & (points[:, 1] < height * (1 - y)))


def _step(a, b, width, height):
    """相邻两帧：(移动量, 背景水平位移)。移动量是所有匹配点水平位移绝对值的中位数（像素，分析尺寸）。"""
    pa, pb = _match(a, b)
    if len(pa) < 6:
        return None, 0.0
    dx = pb[:, 0] - pa[:, 0]
    # 绕车走时，近处（车身）和远处（背景）往相反方向移动；手抖、转手机只会让所有点一起平移。
    # 所以用水平位移的分布宽度（90 分位减 10 分位）当移动量：整体平移抵消掉，只剩绕车转过的角度。
    motion = float(np.percentile(dx, 90) - np.percentile(dx, 10))
    edge = ~_central(pa, width, height, x=0.3, y=0.0)
    background = float(np.median(dx[edge])) if edge.sum() >= 5 else 0.0
    return motion, background


def _similarity(a, b, width, height):
    """b → a 的相似变换（只用画面中间的点），失败返回 None。"""
    pa, pb = _match(a, b)
    keep = _central(pa, width, height) & _central(pb, width, height)
    if keep.sum() < 10:
        return None
    m, inliers = cv2.estimateAffinePartial2D(pb[keep], pa[keep], method=cv2.RANSAC, ransacReprojThreshold=4.0)
    if m is None or inliers is None or inliers.sum() < 8:
        return None
    scale = math.hypot(m[0, 0], m[1, 0])
    angle = math.atan2(m[1, 0], m[0, 0])
    if not 0.85 < scale < 1.18 or abs(angle) > math.radians(8):
        return None
    return m[0, 2], m[1, 2], math.log(scale), angle


def _smooth_circular(values: np.ndarray, radius: int) -> np.ndarray:
    n = len(values)
    out = np.zeros_like(values)
    for i in range(n):
        idx = [(i + k) % n for k in range(-radius, radius + 1)]
        out[i] = values[idx].mean(axis=0)
    return out


def _resize_long(image, edge):
    h, w = image.shape[:2]
    scale = edge / max(h, w)
    if scale >= 1:
        return image
    return cv2.resize(image, (round(w * scale), round(h * scale)), interpolation=cv2.INTER_AREA)


def build(source: Path, out: Path, frames: int = 72, log=lambda step: None) -> dict:
    paths = sorted(p for p in source.iterdir() if p.suffix.lower() in ('.jpg', '.jpeg', '.png'))
    if len(paths) < MIN_CANDIDATES:
        raise ValueError(f'too few frames ({len(paths)}), need at least {MIN_CANDIDATES}')
    log(f'{len(paths)} candidate frames')
    images = _load(paths)
    grays = [_small_gray(i) for i in images]
    feats = [_features(g) for g, _ in grays]
    height, width = grays[0][0].shape[:2]
    warnings: list[str] = []

    # 1. 每一步的移动量
    motion = np.zeros(len(images))
    background = np.zeros(len(images))
    lost = 0
    for i in range(1, len(images)):
        m, bg = _step(feats[i - 1], feats[i], width, height)
        if m is None:
            lost += 1
            m = float(np.median(motion[1:i])) if i > 1 else 0.0
        motion[i] = m
        background[i] = bg
    if lost > len(images) * 0.15:
        warnings.append('blurry')
    cumulative = np.cumsum(motion)
    total = cumulative[-1]
    if total <= 0:
        raise ValueError('the video does not move')

    # 2. 起点：开头站着不动的部分跳过（还没开始走）。连续 3 步都明显在动才算开始走；手抖不算。
    walking = motion > np.median(motion[1:]) * 0.35
    start = 0
    for i in range(1, len(images) - 3):
        if walking[i:i + 3].all():
            start = i - 1
            break

    # 3. 回到起点：走了一大半以后，和起点最像的一帧
    candidates = [i for i in range(start + 1, len(images)) if cumulative[i] - cumulative[start] >= (total - cumulative[start]) * LOOP_MIN_FRACTION]
    scores = [(_inliers(feats[start], feats[i]), i) for i in candidates]
    best, end = max(scores) if scores else (0, len(images) - 1)
    if best < LOOP_MIN_INLIERS:
        warnings.append('no_loop')
        end = len(images) - 1
        moving_end = np.flatnonzero(cumulative < total * 0.99)
        if len(moving_end):
            end = min(end, int(moving_end[-1]) + 1)
    log(f'loop {start}..{end} ({best} inliers)')

    # 4. 按累计移动量均匀挑帧（终点那帧就是起点，不重复要）
    span = cumulative[end] - cumulative[start]
    usable = end - start
    count = frames if usable >= frames else max(12, usable)
    if count < frames:
        warnings.append('few_frames')
    targets = cumulative[start] + span * np.arange(count) / count
    picked = []
    for t in targets:
        i = int(np.searchsorted(cumulative[start:end], t)) + start
        i = min(max(i, start), end - 1)
        if i > start and abs(cumulative[i - 1] - t) < abs(cumulative[i] - t):
            i -= 1
        picked.append(i)

    # 5. 拖动方向：背景往右走（拍的人往右绕）时，车身近处往左走 → 往左拖是下一张
    bg = float(np.median(background[start + 1:end + 1])) if end > start else 0.0
    drag_left_next = bg >= 0

    # 6. 防抖：相邻挑出的帧之间的相似变换，累加成轨迹，沿一圈平滑
    steps = []
    for k in range(count):
        a, b = picked[k - 1] if k else picked[-1], picked[k]
        steps.append(_similarity(feats[a], feats[b], width, height) if k else (0.0, 0.0, 0.0, 0.0))
    if sum(s is None for s in steps) > count * 0.25:
        warnings.append('unstable')
    path = np.zeros((count, 4))
    for k in range(1, count):
        s = steps[k] or (0.0, 0.0, 0.0, 0.0)
        path[k] = path[k - 1] + np.array(s)
    # 回到起点的误差平均分摊掉（一圈走完应该回到 0）
    closing = _similarity(feats[picked[-1]], feats[picked[0]], width, height)
    drift = path[-1] + (np.array(closing) if closing else 0)
    path -= np.outer(np.arange(count) / count, drift)
    smooth = _smooth_circular(path, radius=max(2, count // 18))
    correction = smooth - path

    corrections = []
    for k in range(count):
        tx, ty, log_s, angle = correction[k]
        corrections.append((tx, ty, math.exp(log_s), angle))
    # 修正后四周会露出黑边：统一裁掉最大的那一圈（不超过 MAX_CROP）
    margin = 0.0
    for tx, ty, s, angle in corrections:
        margin = max(margin, abs(tx) / width, abs(ty) / height, abs(1 - s), abs(math.sin(angle)) * 0.6)
    margin = min(MAX_CROP, margin + 0.01)
    if margin >= MAX_CROP:
        warnings.append('shaky')

    (out / 'full').mkdir(parents=True, exist_ok=True)
    (out / 'small').mkdir(parents=True, exist_ok=True)
    size = None
    for k, i in enumerate(picked):
        image = images[i]
        h, w = image.shape[:2]
        scale_full = w / width
        tx, ty, s, angle = corrections[k]
        zoom = 1 / (1 - 2 * margin)
        matrix = cv2.getRotationMatrix2D((w / 2, h / 2), math.degrees(-angle), s * zoom)
        matrix[0, 2] += tx * scale_full * zoom
        matrix[1, 2] += ty * scale_full * zoom
        steady = cv2.warpAffine(image, matrix, (w, h), flags=cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        full = _resize_long(steady, FULL_EDGE)
        small = _resize_long(steady, SMALL_EDGE)
        size = full.shape[1], full.shape[0]
        cv2.imwrite(str(out / 'full' / f'{k:02d}.jpg'), full, [cv2.IMWRITE_JPEG_QUALITY, 82, cv2.IMWRITE_JPEG_PROGRESSIVE, 1])
        cv2.imwrite(str(out / 'small' / f'{k:02d}.jpg'), small, [cv2.IMWRITE_JPEG_QUALITY, 80])
    log(f'{count} frames, crop {margin:.3f}, drag left next: {drag_left_next}')
    return {
        'frames': count,
        'width': size[0],
        'height': size[1],
        'dragLeftNext': bool(drag_left_next),
        'warnings': warnings,
        'start': start,
        'end': end,
        'picked': picked,
    }
