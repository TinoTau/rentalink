"""车内全景的图像处理。只做图像和 IMU 计算，不调用 AI、不读写数据库（这些由后端负责）。

analyze：一段 .insv → 找到最稳的一秒 → 按重力转水平 → 候选帧 + 给 AI 看的小图 + 延长杆方向。
align_local / match_colors：去拍摄者时把同一排另一段的画面对齐、调色后盖上去（build.py 调用）。

拍摄方式：延长杆从车窗（或尾门）横着伸进车里，镜头朝左右两边，伸到位后尽量停住。
相机底部（接延长杆的一端）始终朝着拍摄者，所以拍摄者、手和杆子都在「杆子方向」附近。
同一排从左右两侧车窗各拍一段时，两段的杆子方向正好相反：一段里被人挡住的地方，另一段是干净的。
"""
import json
import subprocess
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

from . import color, equirect, imu, stitch

# Insta360 X5：全景图坐标 = M.T @ IMU 坐标（图像 x = IMU y，图像 y = -IMU x）。
# 2026-11-29 用延长杆横拍的 5 段实拍核对过：转水平后车顶在上、方向盘在右舵一侧。
M = np.array([[0, -1, 0], [1, 0, 0], [0, 0, 1]], float)
W, H = 4096, 2048  # 漫游图尺寸
REVIEW_W = 1536  # 给 AI 看的小图宽度

STEADY_WINDOW = 1.0  # 取最稳的这么长一段（秒）
STEADY_MAX = 0.25  # 这一段陀螺仪平均值超过它（rad/s，约 14°/s）就算没停稳
EDGE = 1.0  # 视频开头和结尾各让开这么多秒（伸进去、拿出来时在晃）
CANDIDATES = 3  # 每段取几帧给 AI 看
LENS_VERTICAL = 0.7  # 镜头光轴和竖直方向夹角的余弦超过这个值：镜头朝上或朝下

# 拍摄者区域：AI 在小图上框出人和手的范围（方位角、俯仰角，度），这里再向外扩一点、边缘渐变。
EXPAND = 6
FEATHER = 5  # 边缘过渡（度）


def probe(insv: Path) -> dict:
    out = subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'stream=codec_type:format_tags=creation_time',
                          '-of', 'json', str(insv)], check=True, capture_output=True, text=True).stdout
    return json.loads(out)


def frame(insv: Path, sec: float, w: int = W) -> np.ndarray:
    """从 .insv 取一帧，拼成 2:1 全景（未转正）。两镜头接缝的处理见 stitch.py。"""
    return stitch.frame(insv, sec, w)


def steadiest(t, gyro, accel):
    """最稳的一段：陀螺仪平均值最小（加速度也接近重力）。返回 (开始, 结束, 平均角速度) 或 None。"""
    dt = float(np.median(np.diff(t)))
    k = max(1, int(round(STEADY_WINDOW / dt)))
    mean = lambda x: np.convolve(x, np.ones(k) / k, mode='valid')
    rate = mean(np.linalg.norm(gyro, axis=1))
    shake = np.abs(mean(np.linalg.norm(accel, axis=1)) - 9.81)
    score = rate + 0.2 * shake
    lo, hi = int(EDGE / dt), len(score) - int(EDGE / dt)
    if hi <= lo:
        return None
    i = lo + int(np.argmin(score[lo:hi]))
    return float(t[i]), float(t[i + k - 1]), float(rate[i])


def gravity(t, accel, start, end):
    """一段时间里的重力：全景图坐标里的「上」方向，以及误差（平均加速度大小和 9.81 的差）。"""
    sel = (t >= start) & (t <= end)
    mean = accel[sel].mean(axis=0)
    return M.T @ (mean / np.linalg.norm(mean)), abs(float(np.linalg.norm(mean)) - 9.81)


def to_yaw_pitch(d):
    return float(np.degrees(np.arctan2(d[0], d[2]))), float(np.degrees(np.arcsin(np.clip(d[1], -1, 1))))


def tick_image(eq: np.ndarray, centre: float = 0.0) -> Image.Image:
    """缩小并画上刻度：红色竖线是方位角（每 30°），蓝色横线是俯仰角。AI 据此报车头方向和人的位置。
    centre：画面正中放哪个方位角（刻度仍标真实的方位角）。传拍摄者的反方向，让图的左右接缝落在拍摄者那边：
    前挡风玻璃不会被接缝切成两半（2026-12-04 从副驾车窗伸进去拍的一段，前挡风正好在接缝上，AI 把方向读错了 55°，
    还因此把前排判成了第三排）。"""
    shift = int(round(-centre / 360 * eq.shape[1]))
    im = Image.fromarray(np.roll(eq, shift, axis=1)).resize((REVIEW_W, REVIEW_W // 2))
    d = ImageDraw.Draw(im)
    first = int(np.ceil((centre - 180) / 30) * 30)
    for yaw in range(first, int(centre + 180) + 1, 30):
        x = (yaw - centre + 180) / 360 * REVIEW_W
        d.line((x, 0, x, REVIEW_W // 2), fill=(255, 0, 0), width=2)
        d.rectangle((x + 2, 4, x + 46, 26), fill=(0, 0, 0))
        d.text((x + 6, 8), str(int(wrap(yaw)) if abs(wrap(yaw)) != 180 else 180), fill=(255, 255, 0))
    for pitch in (-60, -30, 0, 30, 60):
        y = (90 - pitch) / 180 * (REVIEW_W // 2)
        d.line((0, y, REVIEW_W, y), fill=(0, 160, 255), width=1)
        d.rectangle((REVIEW_W - 50, y + 2, REVIEW_W - 2, y + 22), fill=(0, 0, 0))
        d.text((REVIEW_W - 46, y + 5), f'{pitch:+d}', fill=(0, 200, 255))
    return im


def analyze(insv: Path, work: Path) -> dict:
    """结果写到 work/analysis.json。拍摄本身的问题放在 problems（代码见后端 TourRules），不抛异常。"""
    work.mkdir(parents=True, exist_ok=True)
    info = probe(insv)
    result = {'capturedAt': info.get('format', {}).get('tags', {}).get('creation_time'), 'problems': [], 'candidates': [],
              'poleYaw': None, 'polePitch': None}

    def done(*problems):
        result['problems'] = list(problems)
        (work / 'analysis.json').write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
        return result

    if sum(1 for s in info.get('streams', []) if s.get('codec_type') == 'video') != 2:
        return done('not_insv')

    t, gyro, accel = imu.load(str(insv))
    steady = steadiest(t, gyro, accel)
    if steady is None or steady[2] > STEADY_MAX:
        return done('no_steady')
    start, end, _ = steady
    up, error = gravity(t, accel, start, end)
    if abs(up[2]) > LENS_VERTICAL:  # 全景图坐标的 z 轴是前镜头光轴
        return done('lens_vertical')

    level = imu.align(np.array([0, 1, 0]), up)
    # 相机底部（接杆子的一端）是全景图坐标的 -y；转水平后它指向拍摄者。
    result['poleYaw'], result['polePitch'] = (round(v, 1) for v in to_yaw_pitch(level.T @ np.array([0, -1, 0.])))
    for i, sec in enumerate(np.linspace(start, end, CANDIDATES)):
        eq = equirect.rotate(frame(insv, float(sec)), level, W, H)
        Image.fromarray(eq).save(work / f'cand-{i}.jpg', quality=92)
        tick_image(eq, wrap(result['poleYaw'] + 180)).save(work / f'review-{i}.jpg', quality=85)
        result['candidates'].append({'time': round(float(sec), 2), 'image': f'cand-{i}.jpg', 'review': f'review-{i}.jpg',
                                     'gravityError': round(error, 3), 'exposure': round(color.exposure(eq), 3)})
    return done()


# ---------- 合成 ----------

def face_front(eq: np.ndarray, windscreen_yaw: float) -> np.ndarray:
    return np.roll(eq, int(round(-windscreen_yaw / 360 * eq.shape[1])), axis=1)


def wrap(deg):
    return (deg + 180) % 360 - 180


def box_mask(w: int, h: int, box, expand: float = None, feather: float = None) -> np.ndarray:
    """拍摄者区域的权重（0–1，边缘渐变）。box = [方位角起, 方位角止, 俯仰角下, 俯仰角上]，车头已转到 yaw 0 之后的坐标。"""
    if box is None:
        return np.zeros((h, w), np.float32)
    expand = EXPAND if expand is None else expand
    feather = FEATHER if feather is None else feather
    yaw_from, yaw_to, pitch_lo, pitch_hi = box
    yaw = (np.arange(w) + 0.5) / w * 360 - 180
    pitch = 90 - (np.arange(h) + 0.5) / h * 180
    centre, half = wrap((yaw_from + yaw_to) / 2 + (180 if yaw_to < yaw_from else 0)), wrap(yaw_to - yaw_from) % 360 / 2
    dy = np.abs(wrap(yaw - centre))
    wy = np.clip((half + expand + feather - dy) / feather, 0, 1)
    wp = np.clip(np.minimum(pitch - (pitch_lo - expand), (pitch_hi + expand) - pitch) / feather + 1, 0, 1)
    return (wp[:, None] * wy[None, :]).astype(np.float32)


def _gray_small(img, step=8):
    g = img[::step, ::step].astype(np.float32) @ np.array([0.299, 0.587, 0.114], np.float32)
    gy, gx = np.gradient(g)
    return np.hypot(gx, gy)


def align_local(base, other, region, other_mask, margin=25, search=60):
    """
    在 region（要替换的区域）外扩 margin 度的范围里，找让 other 和 base 最吻合的平移（像素），只移动这一块。
    比较边缘强度，排除两段里有人的地方。返回移好的 other（范围外不变）。
    """
    h, w = base.shape[:2]
    ys, xs = np.nonzero(region > 0.01)
    if len(xs) == 0:
        return other
    # 区域可能跨过 ±180°：先把区域中心转到图中间再算
    centre = int(np.angle(np.exp(2j * np.pi * xs / w).mean()) / (2 * np.pi) * w) % w
    roll = w // 2 - centre
    b, o = np.roll(base, roll, axis=1), np.roll(other, roll, axis=1)
    r, om = np.roll(region, roll, axis=1), np.roll(other_mask, roll, axis=1)
    ys, xs = np.nonzero(r > 0.01)
    pad = int(margin / 360 * w)
    y0, y1 = max(ys.min() - pad, 0), min(ys.max() + pad, h)
    x0, x1 = max(xs.min() - pad, 0), min(xs.max() + pad, w)
    step = 4
    gb = _gray_small(b[y0:y1, x0:x1], step)
    go = _gray_small(o[y0:y1, x0:x1], step)
    keep = (np.maximum(r, om)[y0:y1:step, x0:x1:step] < 0.01)[:gb.shape[0], :gb.shape[1]]
    best, best_score = (0, 0), -np.inf
    lim = search // step
    for dy in range(-lim, lim + 1):
        for dx in range(-lim, lim + 1):
            shifted = np.roll(np.roll(go, dy, axis=0), dx, axis=1)
            m = keep.copy()
            if dy > 0: m[:dy] = False
            if dy < 0: m[dy:] = False
            if dx > 0: m[:, :dx] = False
            if dx < 0: m[:, dx:] = False
            if m.sum() < 100:
                continue
            score = np.corrcoef(gb[m], shifted[m])[0, 1]
            if score > best_score:
                best, best_score = (dy * step, dx * step), score
    dy, dx = best
    moved = np.roll(np.roll(o, dy, axis=0), dx, axis=1)
    out = o.copy()
    out[y0:y1, x0:x1] = moved[y0:y1, x0:x1]
    return np.roll(out, -roll, axis=1)


def match_colors(src, ref, valid):
    """把 src 的每个颜色通道的均值和离散度调到和 ref 一致（只看 valid 区域）。"""
    out = src.astype(np.float32)
    for c in range(3):
        s, r = out[..., c][valid], ref[..., c][valid].astype(np.float32)
        out[..., c] = (out[..., c] - s.mean()) / max(s.std(), 1e-3) * r.std() + r.mean()
    return np.clip(out, 0, 255)


