"""按车身结构转正：不按重力，按车自己的线条（车顶边、车窗上下沿、门框、立柱）。

车停在坡上时，按重力转水平的画面里整个车厢是斜的。车厢里的直线大多沿着车的三个方向：
前后（车窗上下沿、车顶纵梁）、左右（仪表台、座椅靠背上沿）、上下（立柱、门框竖边）。
在全景里找出直线段，求一个旋转，让尽量多的线段对准这三个方向；按这个旋转重采样，车厢就是正的，
车头也正好在 yaw 0（顺便修正 AI 估的车头方向的几度误差）。

坐标：等距柱状图，x 右、y 下、z 前（和 stitch.py 一致）。
"""
import cv2
import numpy as np
from scipy.optimize import minimize

SEARCH = 12.0  # 只在已有朝向（重力 + AI 车头方向）附近这么多度内找
VIEW_SIZE = 768
VIEW_FOV = 90.0
MIN_LEN = 0.06  # 线段至少占视图宽度的这么多
TOL = np.sin(np.radians(1.5))  # 线段离某个方向 1.5° 以内算对上


def _rot(rx, ry, rz):
    a, b, g = np.radians([rx, ry, rz])
    Rx = np.array([[1, 0, 0], [0, np.cos(a), -np.sin(a)], [0, np.sin(a), np.cos(a)]])
    Ry = np.array([[np.cos(b), 0, np.sin(b)], [0, 1, 0], [-np.sin(b), 0, np.cos(b)]])
    Rz = np.array([[np.cos(g), -np.sin(g), 0], [np.sin(g), np.cos(g), 0], [0, 0, 1]])
    return Ry @ Rx @ Rz


def _eq_coords(d, w, h):
    """方向 → 等距柱状图像素坐标。"""
    phi = np.arctan2(d[..., 0], d[..., 2])
    th = np.arcsin(np.clip(d[..., 1], -1, 1))
    return ((phi / np.pi + 1) * w - 1) / 2, ((th / (np.pi / 2) + 1) * h - 1) / 2


def eq_dirs(w, h):
    j, i = np.mgrid[0:h, 0:w].astype(np.float32)
    phi = ((2 * i + 1) / w - 1) * np.pi
    th = ((2 * j + 1) / h - 1) * np.pi / 2
    return np.stack([np.cos(th) * np.sin(phi), np.sin(th), np.cos(th) * np.cos(phi)], -1)


def _views():
    out = [(yaw, 0) for yaw in range(0, 360, 45)]
    out += [(yaw, p) for p in (-50, 50) for yaw in range(0, 360, 90)]
    return out


def segments(eq: np.ndarray):
    """在一圈透视视图里找直线段，返回每条线段所在大圆的法向量和权重（长度）。"""
    h, w = eq.shape[:2]
    s = VIEW_SIZE
    f = s / 2 / np.tan(np.radians(VIEW_FOV / 2))
    v, u = np.mgrid[0:s, 0:s].astype(np.float32)
    cam = np.stack([(u - s / 2 + 0.5) / f, (v - s / 2 + 0.5) / f, np.ones_like(u)], -1)
    cam /= np.linalg.norm(cam, axis=-1, keepdims=True)
    lsd = cv2.createLineSegmentDetector()
    normals, weights = [], []
    for yaw, pitch in _views():
        R = _rot(pitch, yaw, 0)
        d = cam @ R.T
        mx, my = _eq_coords(d, w, h)
        view = cv2.remap(eq, mx.astype(np.float32), my.astype(np.float32), cv2.INTER_LINEAR, borderMode=cv2.BORDER_WRAP)
        lines = lsd.detect(cv2.cvtColor(view, cv2.COLOR_RGB2GRAY))[0]
        if lines is None:
            continue
        lines = lines.reshape(-1, 4)
        length = np.hypot(lines[:, 2] - lines[:, 0], lines[:, 3] - lines[:, 1])
        lines, length = lines[length > MIN_LEN * s], length[length > MIN_LEN * s]
        def bearing(x, y):
            c = np.stack([(x - s / 2 + 0.5) / f, (y - s / 2 + 0.5) / f, np.ones_like(x)], -1)
            return (c / np.linalg.norm(c, axis=-1, keepdims=True)) @ R.T
        n = np.cross(bearing(lines[:, 0], lines[:, 1]), bearing(lines[:, 2], lines[:, 3]))
        n /= np.linalg.norm(n, axis=-1, keepdims=True)
        normals.append(n)
        weights.append(length / s)
    return np.concatenate(normals), np.concatenate(weights)


def _cost(params, n, wgt, init=np.eye(3)):
    A = init @ _rot(*params)  # 列 = 车的 x（右）、y（下）、z（前）在当前全景里的方向
    dots = np.abs(n @ A)  # 每条线和三个方向的「不共面」程度
    return np.sum(wgt * np.minimum(np.min(dots, axis=1), TOL) ** 2)


def car_frame(eq: np.ndarray, init: np.ndarray | None = None, search: float = SEARCH) -> tuple[np.ndarray, dict]:
    """找车身方向：返回旋转 A（列 = 车的右、下、前在这张全景里的方向）和说明（修正角、对上的线段比例）。
    init：已经知道的大致方向（比如从另一个拍摄点换算过来的），只在它附近 search 度内找。"""
    init = np.eye(3) if init is None else init
    n, wgt = segments(eq)
    best, best_c = None, np.inf
    grid = np.arange(-search, search + 0.1, 1.5 if search > 5 else 0.5)
    for rx in grid:  # 先粗搜（俯仰、车头方向、侧倾），再细调
        for ry in grid:
            for rz in grid:
                c = _cost((rx, ry, rz), n, wgt, init)
                if c < best_c:
                    best, best_c = (rx, ry, rz), c
    res = minimize(_cost, best, args=(n, wgt, init), method='Nelder-Mead', options={'xatol': 0.02, 'fatol': 1e-9})
    A = init @ _rot(*res.x)
    aligned = float(np.sum(wgt * (np.min(np.abs(n @ A), axis=1) < TOL)) / np.sum(wgt))
    return A, {'pitch': float(res.x[0]), 'yaw': float(res.x[1]), 'roll': float(res.x[2]), 'aligned': aligned}


def apply(eq: np.ndarray, A: np.ndarray) -> np.ndarray:
    h, w = eq.shape[:2]
    d = eq_dirs(w, h) @ A.T
    mx, my = _eq_coords(d, w, h)
    return cv2.remap(eq, mx.astype(np.float32), my.astype(np.float32), cv2.INTER_LINEAR, borderMode=cv2.BORDER_WRAP)
