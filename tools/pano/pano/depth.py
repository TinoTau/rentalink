"""全景深度：每个方向离相机多远（米）。用来在车里自由移动时算视差。

模型：Depth Anything V2（室内、带尺度，vitb，ONNX，约 390 MB，首次使用时下载到仓库根目录的 .models/）。
它只认普通照片，所以把全景切成一圈互相重叠的透视视图分别估，再按重叠区把各视图的尺度对齐、拼回全景。
"""
import os
from pathlib import Path

import cv2
import numpy as np

from .level import _eq_coords, _rot, eq_dirs

MODEL_URL = 'https://github.com/fabio-sim/Depth-Anything-ONNX/releases/download/v2.0.0/depth_anything_v2_vitb_indoor_dynamic.onnx'
# 模型放在仓库根目录的 .models/（已在 .gitignore）；服务器上用环境变量 RENTALINK_MODELS 指到数据卷
MODEL_DIR = Path(os.environ.get('RENTALINK_MODELS') or Path(__file__).resolve().parents[3] / '.models')
INPUT = 518
FOV = 100.0
OUT_W = 1024  # 深度图宽度（够网格用了）
MAX_DEPTH = 6.0  # 车里最远就是窗外，再远的一律按这个算（窗外的东西不需要视差）
_MEAN = np.array([0.485, 0.456, 0.406], np.float32)
_STD = np.array([0.229, 0.224, 0.225], np.float32)


def _views():
    v = [(0, yaw) for yaw in range(0, 360, 45)]
    v += [(p, yaw) for p in (-55, 55) for yaw in range(0, 360, 90)]
    v += [(-90, 0), (90, 0)]
    return v


def _session(model: Path | None):
    import onnxruntime as ort
    path = model or MODEL_DIR / Path(MODEL_URL).name
    if not path.exists():
        import urllib.request
        path.parent.mkdir(parents=True, exist_ok=True)
        urllib.request.urlretrieve(MODEL_URL, path.with_suffix('.part'))
        path.with_suffix('.part').rename(path)
    return ort.InferenceSession(str(path), providers=['CPUExecutionProvider'])


def estimate(eq: np.ndarray, model: Path | None = None) -> np.ndarray:
    """eq：已转正的全景（RGB）。返回 OUT_W × OUT_W/2 的距离图（米，沿视线方向）。"""
    sess = _session(model)
    h, w = eq.shape[:2]
    s = INPUT
    f = s / 2 / np.tan(np.radians(FOV / 2))
    v, u = np.mgrid[0:s, 0:s].astype(np.float32)
    cam = np.stack([(u - s / 2 + 0.5) / f, (v - s / 2 + 0.5) / f, np.ones_like(u)], -1)
    cosang = 1 / np.linalg.norm(cam, axis=-1)
    cam = cam * cosang[..., None]
    ow, oh = OUT_W, OUT_W // 2
    dirs = eq_dirs(ow, oh)
    logs, weights = [], []
    for pitch, yaw in _views():
        R = _rot(pitch, yaw, 0)
        mx, my = _eq_coords(cam @ R.T, w, h)
        view = cv2.remap(eq, mx.astype(np.float32), my.astype(np.float32), cv2.INTER_LINEAR,
                         borderMode=cv2.BORDER_WRAP)
        x = ((view.astype(np.float32) / 255 - _MEAN) / _STD).transpose(2, 0, 1)[None]
        z = sess.run(None, {'image': x})[0][0]  # 沿光轴的深度
        rng = z / cosang  # → 沿视线的距离
        # 把这个视图贴回全景：全景每个方向投到这个视图里取值
        dl = dirs @ R  # 全景方向在视图相机坐标里
        ok = dl[..., 2] > 0.2
        px = dl[..., 0] / np.maximum(dl[..., 2], 1e-6) * f + s / 2 - 0.5
        py = dl[..., 1] / np.maximum(dl[..., 2], 1e-6) * f + s / 2 - 0.5
        ok &= (px >= 0) & (px <= s - 1) & (py >= 0) & (py <= s - 1)
        val = cv2.remap(np.log(np.maximum(rng, 0.05)).astype(np.float32), px.astype(np.float32), py.astype(np.float32),
                        cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        r = np.hypot(px - s / 2, py - s / 2) / (s / 2)
        wgt = np.where(ok, np.clip(1 - r, 0, 1) ** 2 + 1e-3, 0).astype(np.float32)
        logs.append(np.where(ok, val, 0).astype(np.float32))
        weights.append(wgt)
    logs, weights = np.stack(logs), np.stack(weights)
    # 各视图的尺度略有出入：在重叠处求每个视图的 log 尺度偏移（最小二乘，平均为 0）
    n = len(logs)
    A, b = [], []
    for i in range(n):
        for j in range(i + 1, n):
            both = (weights[i] > 0.05) & (weights[j] > 0.05)
            if both.sum() < 200:
                continue
            d = np.median(logs[i][both] - logs[j][both])
            row = np.zeros(n)
            row[i], row[j] = 1, -1  # 使 log_i + o_i ≈ log_j + o_j
            A.append(row)
            b.append(-d)
    A.append(np.ones(n))
    b.append(0.0)
    off = np.linalg.lstsq(np.array(A), np.array(b), rcond=None)[0]
    fused = np.sum((logs + off[:, None, None]) * weights, 0) / np.maximum(weights.sum(0), 1e-6)
    out = np.minimum(np.exp(fused), MAX_DEPTH).astype(np.float32)
    return cv2.medianBlur(out, 5)  # 去掉零星的噪点，边缘保留


def _box(img, r):
    return cv2.blur(img, (2 * r + 1, 2 * r + 1), borderType=cv2.BORDER_REFLECT)


def refine(dmap: np.ndarray, eq: np.ndarray, width: int = 2048) -> np.ndarray:
    """把深度放大到 width，并让前后物体的交界贴着照片里的边缘：
    1. 以照片的灰度为引导做引导滤波（log 深度），交界从模型给的软边变成跟着颜色走；
    2. 交界附近的像素归到离它更近的那一边（前景或背景），不留中间值。
    查看器按这张图逐像素决定哪里是前景的边，走动时边缘是平滑的，不是网格的锯齿。"""
    h = width // 2
    guide = cv2.cvtColor(cv2.resize(eq, (width, h), interpolation=cv2.INTER_AREA), cv2.COLOR_RGB2GRAY).astype(np.float32) / 255
    p = cv2.resize(np.log(np.maximum(dmap, 0.05)), (width, h), interpolation=cv2.INTER_LINEAR)
    r, eps = 6, 2e-3
    mean_i, mean_p = _box(guide, r), _box(p, r)
    cov = _box(guide * p, r) - mean_i * mean_p
    var = _box(guide * guide, r) - mean_i * mean_i
    a = cov / (var + eps)
    b = mean_p - a * mean_i
    q = _box(a, r) * guide + _box(b, r)
    kernel = np.ones((7, 7), np.uint8)
    lo, hi = cv2.erode(q, kernel), cv2.dilate(q, kernel)
    edge = hi - lo > np.log(1.25)
    q = np.where(edge, np.where(q - lo < hi - q, lo, hi), q)
    return np.exp(q).astype(np.float32)
