"""把 .insv 的两个鱼眼镜头拼成一张 2:1 全景，消除两镜头之间的接缝。

为什么不用 ffmpeg 的 v360 直接拼：
1. 镜头不是理想等距鱼眼。用相机自己写在 .insv 文件尾部的标定参数（单位球 Mei 模型 + 畸变 + 光心）投影。
2. 两个镜头前后相距约 3 厘米。车里的东西离镜头只有 0.3–1 米，接缝两边会错开 2–6°（远处窗外几乎不错开）。
   v360 只能硬接，所以座椅、窗框在接缝处断开。这里在接缝两侧各 STITCH_BAND 度的重叠带里算光流，
   两边各往中间挪一半再渐变混合（全景相机自带软件的「动态拼接」也是这个思路）。
3. 两个镜头的曝光、色温略有不同，在重叠带里按中位数配平。

坐标系和 ffmpeg v360 输出一致（x 右、y 下、z 前），所以后面按 IMU 转水平的代码不用改。
"""
import re
import subprocess
import tempfile
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

STITCH_BAND = 7.0  # 接缝两侧各混合多少度（镜头能看到约 100°，重叠带只有 ±10°，边缘有暗角和紫边）
FLOW_BAND = 12.0  # 算光流时多取一点上下文

# 没读到标定时的备用值（Insta360 X5，2026-11-29 那台相机写在文件里的值），按 5376 宽的照片标定
_FALLBACK = '2_2.000000_4279.330_4279.730_2696.810_2681.740_0.486_-0.344_89.819_0.000000_0.000000_0.000000_0.19967891_1.94326627_-2.95150661_-0.00020893_-0.00325214_10752_5376_113_2.000000_4284.240_4284.690_8076.050_2686.350_-0.138_-0.211_88.933_-0.002785_0.000260_-0.031459_0.19339009_2.00585604_-3.12871480_-0.00233064_-0.00168187_10752_5376_113'
_PATTERN = re.compile(rb'2_2\.0+_[-0-9._]+?_10752_5376_\d+_2\.0+_[-0-9._]+?_10752_5376_\d+')


def calibration(insv: Path, lens_size: int) -> list[dict]:
    """读 .insv 尾部的镜头标定（两组：左半边镜头、右半边镜头）。"""
    with open(insv, 'rb') as f:
        f.seek(0, 2)
        size = f.tell()
        f.seek(max(0, size - 4_000_000))
        tail = f.read()
    m = _PATTERN.search(tail)
    text = m.group(0).decode() if m else _FALLBACK
    v = [float(x) for x in text.split('_')]
    lenses = []
    # 开头一个 2 是模型编号；之后每个镜头 19 个数：xi fx fy cx cy 三个旋转 三个平移 k1 k2 k3 p1 p2 宽 高 ?
    for k, part in enumerate((v[1:20], v[20:39])):
        xi, fx, fy, cx, cy, rx, ry, rz, tx, ty, tz, k1, k2, k3, p1, p2, full_w, full_h = part[:18]
        s = lens_size / full_h
        lenses.append(dict(xi=xi, fx=fx * s, fy=fy * s, cx=(cx - k * full_h) * s, cy=cy * s,
                           k=(k1, k2, k3), p=(p1, p2), rot=(rx, ry, -(rz - 90))))
    return lenses


def _rot(a, b, g):
    a, b, g = np.radians([a, b, g])
    rx = np.array([[1, 0, 0], [0, np.cos(a), -np.sin(a)], [0, np.sin(a), np.cos(a)]])
    ry = np.array([[np.cos(b), 0, np.sin(b)], [0, 1, 0], [-np.sin(b), 0, np.cos(b)]])
    rz = np.array([[np.cos(g), -np.sin(g), 0], [np.sin(g), np.cos(g), 0], [0, 0, 1]])
    return rz @ ry @ rx


def _lens_map(c: dict, d: np.ndarray, back: bool):
    """方向（v360 坐标） → 这个镜头图上的像素位置，以及和光轴的夹角（度）。
    左半边的镜头朝 v360 的 -z，右半边朝 +z（和 v360 的前后正好相反，2026-11-29 对照核过）。"""
    x, y, z = -d[..., 0], d[..., 1], -d[..., 2]
    if back:
        x, z = -x, -z
    l = np.stack([x, y, z], -1) @ _rot(*c['rot']).T
    X, Y, Z = l[..., 0], l[..., 1], l[..., 2]
    den = Z + c['xi']
    xu, yu = X / den, Y / den
    r2 = xu * xu + yu * yu
    k1, k2, k3 = c['k']
    p1, p2 = c['p']
    rad = 1 + k1 * r2 + k2 * r2 * r2 + k3 * r2 ** 3
    xd = xu * rad + 2 * p1 * xu * yu + p2 * (r2 + 2 * xu * xu)
    yd = yu * rad + p1 * (r2 + 2 * yu * yu) + 2 * p2 * xu * yu
    u = (c['fx'] * xd + c['cx']).astype(np.float32)
    v = (c['fy'] * yd + c['cy']).astype(np.float32)
    return u, v, np.degrees(np.arccos(np.clip(Z, -1, 1)))


def _sample(img, u, v):
    return cv2.remap(img, u, v, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REFLECT)


# 接缝坐标：以左镜头光轴（v360 的 -z）为北极，接缝就是赤道，重叠带是赤道附近的一条横带。
_AXIS = np.array([0, 0, -1.0])
_E1 = np.array([1, 0, 0.0])
_E2 = np.array([0, 1, 0.0])


def _band_dirs(w: int, band: float):
    h = int(round(2 * band / 360 * w))
    j, i = np.mgrid[0:h, 0:w].astype(np.float32)
    lon = (i + 0.5) / w * 2 * np.pi - np.pi
    lat = np.radians(band - (j + 0.5) / h * 2 * band)
    d = (np.sin(lat)[..., None] * _AXIS
         + np.cos(lat)[..., None] * (np.cos(lon)[..., None] * _E1 + np.sin(lon)[..., None] * _E2))
    return d, np.degrees(lat)


def _gains(a, b, valid):
    """右镜头乘上这个系数，颜色就和左镜头一致（各取一半：左镜头除以平方根，右镜头乘以平方根）。"""
    ga = np.median(a[valid].reshape(-1, 3).astype(np.float32) + 1, axis=0)
    gb = np.median(b[valid].reshape(-1, 3).astype(np.float32) + 1, axis=0)
    return np.clip(ga / gb, 0.7, 1.4)


_MAPS: dict = {}


def _maps(cal: list[dict], w: int) -> dict:
    """投影表只和标定、尺寸有关，同一段视频取几帧时只算一次。"""
    key = (repr(cal), w)
    if key not in _MAPS:
        h = w // 2
        d, lat = _band_dirs(w, FLOW_BAND)
        ua, va, _ = _lens_map(cal[0], d, False)
        ub, vb, _ = _lens_map(cal[1], d, True)
        j, i = np.mgrid[0:h, 0:w].astype(np.float32)
        phi = ((2 * i + 1) / w - 1) * np.pi
        th = ((2 * j + 1) / h - 1) * np.pi / 2
        dd = np.stack([np.cos(th) * np.sin(phi), np.sin(th), np.cos(th) * np.cos(phi)], -1)
        fa = _lens_map(cal[0], dd, False)[:2]
        fb = _lens_map(cal[1], dd, True)[:2]
        plat = np.degrees(np.arcsin(np.clip(dd @ _AXIS, -1, 1)))
        plon = np.arctan2(dd @ _E2, dd @ _E1)
        band_h = d.shape[0]
        _MAPS.clear()
        _MAPS[key] = dict(
            band_a=(ua, va), band_b=(ub, vb), lat=lat, full_a=fa, full_b=fb,
            front=(plat >= 0)[..., None], in_band=(np.abs(plat) < STITCH_BAND)[..., None],
            bu=((plon + np.pi) / (2 * np.pi) * w - 0.5).astype(np.float32),
            bv=((FLOW_BAND - plat) / (2 * FLOW_BAND) * band_h - 0.5).astype(np.float32))
    return _MAPS[key]


def stitch(lens0: np.ndarray, lens1: np.ndarray, cal: list[dict], w: int) -> np.ndarray:
    m = _maps(cal, w)
    # 1. 重叠带：两个镜头各投一份，配平颜色，算光流
    a = _sample(lens0, *m['band_a'])
    b = _sample(lens1, *m['band_b'])
    lat = m['lat']
    g = _gains(a, b, np.abs(lat) <= STITCH_BAND)
    ga, gb = 1 / np.sqrt(g), np.sqrt(g)
    a = np.clip(a * ga, 0, 255).astype(np.uint8)
    b = np.clip(b * gb, 0, 255).astype(np.uint8)
    pad = w // 16  # 经度首尾相接
    gray = lambda im: cv2.cvtColor(np.concatenate([im[:, -pad:], im, im[:, :pad]], 1), cv2.COLOR_RGB2GRAY)
    dis = cv2.DISOpticalFlow_create(cv2.DISOPTICAL_FLOW_PRESET_MEDIUM)
    flow = dis.calc(gray(a), gray(b), None)[:, pad:-pad]
    flow = cv2.GaussianBlur(flow, (0, 0), 3)
    # 2. 混合：左镜头权重从带子上沿的 1 渐变到下沿的 0，两边各往中间挪，接缝处的东西就对上了
    t = np.clip((lat + STITCH_BAND) / (2 * STITCH_BAND), 0, 1)
    wa = (t * t * (3 - 2 * t)).astype(np.float32)
    jj, ii = np.mgrid[0:a.shape[0], 0:w].astype(np.float32)
    warp = lambda im, s: cv2.remap(im, (ii + s * flow[..., 0]) % w, jj + s * flow[..., 1],
                                   cv2.INTER_LINEAR, borderMode=cv2.BORDER_REFLECT)
    blended = warp(a, -(1 - wa)) * wa[..., None] + warp(b, wa) * (1 - wa[..., None])
    # 3. 整张图：离接缝远的地方直接取各自镜头，带子里取混合结果
    out = np.where(m['front'], _sample(lens0, *m['full_a']) * ga, _sample(lens1, *m['full_b']) * gb)
    from_band = cv2.remap(blended.astype(np.float32), m['bu'], m['bv'], cv2.INTER_LINEAR, borderMode=cv2.BORDER_WRAP)
    out = np.where(m['in_band'], from_band, out)
    return np.clip(out, 0, 255).astype(np.uint8)


def frame(insv: Path, sec: float, w: int) -> np.ndarray:
    """从 .insv 取一帧，拼成 w×w/2 的全景（未转正，坐标和 v360 一致）。"""
    with tempfile.TemporaryDirectory() as tmp:
        lenses = []
        for s in (0, 1):
            png = Path(tmp) / f'l{s}.png'
            subprocess.run(['ffmpeg', '-v', 'error', '-y', '-ss', f'{sec:.3f}', '-i', str(insv), '-map', f'0:v:{s}',
                            '-frames:v', '1', '-update', '1', str(png)], check=True, capture_output=True)
            lenses.append(np.asarray(Image.open(png).convert('RGB')))
    return stitch(lenses[0], lenses[1], calibration(insv, lenses[0].shape[0]), w)
