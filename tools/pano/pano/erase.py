"""抹掉拍摄者：在全景里把站在车窗外举着相机的人（和伸进来的手）找出来，用周围的画面补上。

为什么不再用同一排另一段的真实画面去盖（2026-12-05 起）：
  两段是从左右两个车窗伸进去拍的，相机相距约一米。车里的东西离相机只有几十厘米到一米多，
  同一个方向在另一段里看到的是完全不同的东西（实测前排：盖上去的是第二排的座椅），盖哪都会错位、出重影。
现在的做法：
  1. 以拍摄者为中心切一张透视图（不变形），用人像分割模型（U²-Net human seg）找出人，扩几个像素；
  2. 只把人那一块交给补图模型（LaMa）按周围补上——人在车窗外，补出来的基本是窗外的树、房子、草地，
     车内的东西（车门、窗框、座椅）不在遮罩里，保持原样；
  3. 补好的透视图贴回全景，只替换遮罩里的像素，边缘渐变。
人太大（比如从尾门拍、人就站在镜头旁边）补不好，原样保留，交给车主决定是否补拍。

模型首次使用时下载到 MODEL_DIR（和深度模型同一个目录）。
"""
from pathlib import Path

import cv2
import numpy as np

from .depth import MODEL_DIR

SEG_URL = 'https://github.com/danielgatis/rembg/releases/download/v0.0.0/u2net_human_seg.onnx'
LAMA_URL = 'https://github.com/opencv/opencv_zoo/raw/main/models/inpainting_lama/inpainting_lama_2025jan.onnx'
VIEW = 1024          # 透视图边长（像素）
FOV = 80.0           # 透视图视角（度）
SEG_THRESHOLD = 0.3
GROW = 0.02         # 遮罩外扩（相对透视图边长）
MAX_AREA = 0.3      # 人占透视图超过这么多：补不好，不补（实测从尾门拍、人站在镜头旁边：0.34）
_MEAN = np.array([0.485, 0.456, 0.406], np.float32)
_STD = np.array([0.229, 0.224, 0.225], np.float32)
_sessions = {}


def _session(url: str):
    if url not in _sessions:
        import onnxruntime as ort
        path = MODEL_DIR / Path(url).name
        if not path.exists():
            import urllib.request
            path.parent.mkdir(parents=True, exist_ok=True)
            urllib.request.urlretrieve(url, path.with_suffix('.part'))
            path.with_suffix('.part').rename(path)
        options = ort.SessionOptions()
        options.log_severity_level = 3
        _sessions[url] = ort.InferenceSession(str(path), options, providers=['CPUExecutionProvider'])
    return _sessions[url]


def _basis(yaw: float, pitch: float):
    """透视图的前、右、下三个方向（全景坐标：x 右、y 下、z 前；pitch 向上为正）。"""
    c, p = np.radians(yaw), np.radians(pitch)
    f = np.array([np.cos(p) * np.sin(c), -np.sin(p), np.cos(p) * np.cos(c)])
    r = np.cross(f, [0.0, -1.0, 0.0])
    r /= np.linalg.norm(r)
    d = np.cross(f, r)
    return f, r, d


def _view(eq, f, r, d, size, focal):
    h, w = eq.shape[:2]
    v, u = np.mgrid[0:size, 0:size].astype(np.float32)
    rays = f + ((u - size / 2 + 0.5) / focal)[..., None] * r + ((v - size / 2 + 0.5) / focal)[..., None] * d
    rays /= np.linalg.norm(rays, axis=-1, keepdims=True)
    phi = np.arctan2(rays[..., 0], rays[..., 2])
    th = np.arcsin(np.clip(rays[..., 1], -1, 1))
    mx = ((phi / np.pi + 1) * w - 1) / 2
    my = ((th / (np.pi / 2) + 1) * h - 1) / 2
    return cv2.remap(eq, mx.astype(np.float32), my.astype(np.float32), cv2.INTER_LINEAR, borderMode=cv2.BORDER_WRAP)


def _segment(view):
    x = cv2.resize(view, (320, 320), interpolation=cv2.INTER_AREA).astype(np.float32) / 255
    x = ((x - _MEAN) / _STD).transpose(2, 0, 1)[None].astype(np.float32)
    s = _session(SEG_URL)
    out = s.run(None, {s.get_inputs()[0].name: x})[0][0, 0]
    out = (out - out.min()) / (out.max() - out.min() + 1e-6)
    return cv2.resize(out, (view.shape[1], view.shape[0]), interpolation=cv2.INTER_LINEAR)


def _inpaint(view, mask):
    s = _session(LAMA_URL)
    img = cv2.resize(view, (512, 512), interpolation=cv2.INTER_AREA).astype(np.float32) / 255
    m = (cv2.resize(mask.astype(np.uint8), (512, 512), interpolation=cv2.INTER_NEAREST) > 0).astype(np.float32)
    out = s.run(None, {'image': img.transpose(2, 0, 1)[None], 'mask': m[None, None]})[0][0].transpose(1, 2, 0)
    out = np.clip(out, 0, 255).astype(np.uint8)
    return cv2.resize(out, (view.shape[1], view.shape[0]), interpolation=cv2.INTER_CUBIC)


def _lower_body(view, mask):
    """车窗没摇到底时，窗户下面一截隔着有色玻璃，人在那里暗一截，分割模型常漏掉（实测第二排：衣服下摆和字留在窗上）。
    把人下半身那一块单独切出来、拉亮对比度再分割一次，和原来的结果合起来。"""
    ys, xs = np.nonzero(mask)
    if len(ys) == 0:
        return mask
    size = mask.shape[0]
    top, bottom = int(ys.min()), int(ys.max())
    y0 = top + (bottom - top) // 3
    y1 = min(bottom + int((bottom - top) * 0.6), size)
    x0, x1 = max(int(xs.min()) - int(size * 0.04), 0), min(int(xs.max()) + int(size * 0.04), size)
    crop = view[y0:y1, x0:x1]
    if crop.shape[0] < 32 or crop.shape[1] < 32:
        return mask
    lab = cv2.cvtColor(crop, cv2.COLOR_RGB2LAB)
    lab[..., 0] = cv2.createCLAHE(clipLimit=4.0, tileGridSize=(4, 4)).apply(lab[..., 0])
    extra = (_segment(cv2.cvtColor(lab, cv2.COLOR_LAB2RGB)) > 0.5).astype(np.uint8)
    out = mask.copy()
    out[y0:y1, x0:x1] |= extra
    # 只要和原来的人连在一起的部分
    n, labels = cv2.connectedComponents(out)
    ids = np.unique(labels[mask > 0])
    return np.isin(labels, ids[ids > 0]).astype(np.uint8)


def erase(eq: np.ndarray, box) -> tuple[np.ndarray, float]:
    """eq：已转正的全景（RGB uint8）；box：拍摄者范围 [方位角起, 方位角止, 俯仰角下, 俯仰角上]（同一坐标）。
    返回 (处理后的全景, 抹掉的人在透视图里占的比例)。比例为 0：没找到人；> MAX_AREA：人太大，没有补（原图返回）。"""
    yaw_from, yaw_to, low, high = box
    centre = ((yaw_from + ((yaw_to - yaw_from) % 360) / 2) + 180) % 360 - 180
    pitch = float(np.clip((low + high) / 2, -10, 20))
    f, r, d = _basis(centre, pitch)
    focal = VIEW / 2 / np.tan(np.radians(FOV / 2))
    view = _view(eq, f, r, d, VIEW, focal)

    prob = _segment(view)
    mask = (prob > SEG_THRESHOLD).astype(np.uint8)
    # 只要和拍摄者那块（陀螺仪 + AI 给的范围）挨着的人：窗外路过的人、座椅上的图案不算
    n, labels, stats, cent = cv2.connectedComponentsWithStats(mask)
    keep = np.zeros_like(mask)
    half = np.tan(np.radians(min(((yaw_to - yaw_from) % 360) / 2 + 15, FOV / 2))) * focal
    for k in range(1, n):
        cx = cent[k][0] - VIEW / 2
        if abs(cx) <= half and stats[k, cv2.CC_STAT_AREA] > VIEW * VIEW * 0.002:
            keep[labels == k] = 1
    keep = _lower_body(view, keep)
    area = float(keep.mean())
    if area == 0 or area > MAX_AREA:
        return eq, area
    grow = max(3, int(VIEW * GROW)) | 1
    keep = cv2.morphologyEx(keep, cv2.MORPH_CLOSE, np.ones((grow * 2 + 1, grow * 2 + 1), np.uint8))
    keep = cv2.dilate(keep, np.ones((grow, grow), np.uint8))
    filled = _inpaint(view, keep)

    # 贴回全景：只处理透视图能看到的那一片
    h, w = eq.shape[:2]
    j, i = np.mgrid[0:h, 0:w].astype(np.float32)
    phi = ((2 * i + 1) / w - 1) * np.pi
    th = ((2 * j + 1) / h - 1) * np.pi / 2
    dirs = np.stack([np.cos(th) * np.sin(phi), np.sin(th), np.cos(th) * np.cos(phi)], -1)
    z = dirs @ f
    x = dirs @ r
    y = dirs @ d
    with np.errstate(divide='ignore', invalid='ignore'):
        u = np.where(z > 0.1, focal * x / z + VIEW / 2 - 0.5, -1)
        v = np.where(z > 0.1, focal * y / z + VIEW / 2 - 0.5, -1)
    soft = cv2.GaussianBlur(keep.astype(np.float32), (0, 0), grow / 2)
    alpha = cv2.remap(soft, u.astype(np.float32), v.astype(np.float32), cv2.INTER_LINEAR, borderValue=0)
    patch = cv2.remap(filled, u.astype(np.float32), v.astype(np.float32), cv2.INTER_LINEAR, borderValue=0)
    alpha = np.clip(alpha, 0, 1)[..., None]
    out = eq.astype(np.float32) * (1 - alpha) + patch.astype(np.float32) * alpha
    return np.clip(out, 0, 255).astype(np.uint8), area
