"""生成示例车内全景（2:1 等距柱状投影 JPG），用于测试全景查看器。

不是照片：用简单几何体（车厢、座椅、中控台、车窗外的南岛风景）做光线投射渲染。
拿到 Insta360 X5 拍的真实全景后，替换 frontend/public/samples/<车辆>/pano-*.jpg 即可。

用法：python make_panoramas.py <输出目录>
依赖：numpy、Pillow
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

W, H = int(__import__("os").environ.get("PANO_W", 4096)), int(__import__("os").environ.get("PANO_W", 4096)) // 2

# 车厢坐标：x 向右，y 向上，z 向前；单位约为米，原点在前排两座中间、眼睛高度。
CABIN = dict(x=(-0.78, 0.78), y=(-0.62, 0.62), z=(-1.55, 1.05))

CARS = {
    'rav4': dict(seat=(58, 58, 62), trim=(40, 40, 44), head=(196, 192, 184), dash=(34, 34, 38), accent=(70, 110, 170),
                 views={'front': (0.0, 0.0, 0.05), 'rear': (0.0, -0.02, -0.95)}),
    'estima': dict(seat=(150, 132, 108), trim=(92, 82, 70), head=(214, 206, 192), dash=(60, 54, 48), accent=(140, 110, 70),
                   views={'front': (0.0, 0.0, 0.05)}),
    'aqua': dict(seat=(70, 70, 76), trim=(48, 48, 54), head=(200, 198, 194), dash=(38, 38, 42), accent=(190, 80, 70),
                 views={'front': (0.0, 0.0, 0.05)}),
}


def boxes(c):
    """车内物体：(xmin,xmax, ymin,ymax, zmin,zmax, 颜色)。"""
    s, t, d = c['seat'], c['trim'], c['dash']
    out = []
    for sign in (-1, 1):  # 两个前座
        x0, x1 = sorted((sign * 0.20, sign * 0.68))
        out += [
            (x0, x1, -0.62, -0.38, -0.25, 0.30, s),          # 坐垫
            (x0, x1, -0.38, 0.22, -0.40, -0.24, s),          # 靠背
            (x0 + 0.1, x1 - 0.1, 0.26, 0.42, -0.40, -0.28, s),  # 头枕
        ]
    out += [
        (-0.72, 0.72, -0.62, -0.36, -1.20, -0.75, s),        # 后排坐垫
        (-0.72, 0.72, -0.36, 0.20, -1.40, -1.20, s),         # 后排靠背
        (-0.13, 0.13, -0.62, -0.30, -0.25, 0.85, t),         # 中控台
        (-0.78, 0.78, -0.62, -0.08, 0.80, 1.05, d),          # 仪表台
    ]
    return out


def outside(dx, dy, dz):
    """车窗外：天空、雪山、湖、草地，按射线方向着色。"""
    yaw = np.arctan2(dx, dz)
    pitch = np.arcsin(np.clip(dy, -1, 1))
    sky = np.stack([120 + 60 * (1 - pitch), 170 + 50 * (1 - pitch), 235 + 0 * pitch], -1)
    ridge = 0.10 + 0.06 * np.sin(3 * yaw) + 0.035 * np.sin(7 * yaw + 1.3) + 0.02 * np.sin(13 * yaw + 0.4)
    mountain = pitch < ridge
    snow = mountain & (pitch > ridge - 0.035)
    lake = pitch < 0.0
    grass = pitch < -0.05
    col = sky
    col = np.where(mountain[..., None], np.array([92, 108, 132]), col)
    col = np.where(snow[..., None], np.array([236, 240, 246]), col)
    col = np.where(lake[..., None], np.array([70, 150, 175]), col)
    col = np.where(grass[..., None], np.array([96, 140, 72]), col)
    return col


def render(c, eye):
    u = (np.arange(W) + 0.5) / W
    v = (np.arange(H) + 0.5) / H
    yaw = (u * 2 - 1) * np.pi
    pitch = (0.5 - v) * np.pi
    yaw, pitch = np.meshgrid(yaw, pitch)
    dx, dy, dz = np.cos(pitch) * np.sin(yaw), np.sin(pitch), np.cos(pitch) * np.cos(yaw)
    ox, oy, oz = eye

    best = np.full(dx.shape, np.inf)
    color = np.zeros(dx.shape + (3,))
    normal = np.zeros(dx.shape + (3,))

    def consider(t, hit, col, n):
        nonlocal best
        take = hit & (t > 1e-4) & (t < best)
        best = np.where(take, t, best)
        color[take] = col[take] if np.ndim(col) == 3 else col
        normal[take] = n

    # 车厢内壁（从里面看）
    (x0, x1), (y0, y1), (z0, z1) = CABIN['x'], CABIN['y'], CABIN['z']
    with np.errstate(divide='ignore', invalid='ignore'):
        for axis, lo, hi, d, o in (('x', x0, x1, dx, ox), ('y', y0, y1, dy, oy), ('z', z0, z1, dz, oz)):
            for plane, n_sign in ((lo, 1), (hi, -1)):
                t = (plane - o) / d
                px, py, pz = ox + t * dx, oy + t * dy, oz + t * dz
                inside = (px >= x0 - 1e-6) & (px <= x1 + 1e-6) & (py >= y0 - 1e-6) & (py <= y1 + 1e-6) & (pz >= z0 - 1e-6) & (pz <= z1 + 1e-6)
                n = np.zeros(3)
                n['xyz'.index(axis)] = n_sign
                col = np.broadcast_to(np.array(c['trim'], float), dx.shape + (3,)).copy()
                if axis == 'y' and plane == y1:
                    col[:] = c['head']
                if axis == 'y' and plane == y0:
                    col[:] = (30, 30, 32)
                # 车窗：前挡风、侧窗、后窗
                if axis == 'z' and plane == z1:
                    win = (py > -0.08) & (np.abs(px) < 0.70)
                elif axis == 'z' and plane == z0:
                    win = (py > 0.12) & (np.abs(px) < 0.62)
                elif axis == 'x':
                    win = (py > 0.02) & (py < 0.50) & (pz > -1.35) & (pz < 0.85) & (np.abs(pz + 0.33) > 0.04)
                else:
                    win = np.zeros(dx.shape, bool)
                view = outside(dx, dy, dz)
                col = np.where(win[..., None], view, col)
                consider(t, inside, col, n)

        # 车内物体
        for bx0, bx1, by0, by1, bz0, bz1, bcol in boxes(c):
            tx0, tx1 = (bx0 - ox) / dx, (bx1 - ox) / dx
            ty0, ty1 = (by0 - oy) / dy, (by1 - oy) / dy
            tz0, tz1 = (bz0 - oz) / dz, (bz1 - oz) / dz
            tmin = np.maximum.reduce([np.minimum(tx0, tx1), np.minimum(ty0, ty1), np.minimum(tz0, tz1)])
            tmax = np.minimum.reduce([np.maximum(tx0, tx1), np.maximum(ty0, ty1), np.maximum(tz0, tz1)])
            hit = (tmax >= tmin) & (tmax > 0) & (tmin > 0)
            # 命中面的法线
            n = np.zeros(dx.shape + (3,))
            for i, (a, b) in enumerate(((tx0, tx1), (ty0, ty1), (tz0, tz1))):
                face = np.isclose(tmin, np.minimum(a, b))
                n[face, i] = np.where(a < b, -1, 1)[face]
            take = hit & (tmin < best)
            best = np.where(take, tmin, best)
            color[take] = bcol
            normal[take] = n[take]

    # 仪表台上的细节：屏幕、仪表、方向盘（新西兰右舵）
    px, py, pz = ox + best * dx, oy + best * dy, oz + best * dz
    on_dash = (pz > 0.79) & (py < -0.07) & (py > -0.62)
    screen = on_dash & (np.abs(px) < 0.13) & (py > -0.30) & (py < -0.12)
    color[screen] = (16, 24, 40)
    color[screen & ((py * 40).astype(int) % 3 == 0)] = (40, 90, 160)
    cluster = on_dash & (px > 0.18) & (px < 0.55) & (py > -0.22) & (py < -0.09)
    color[cluster] = (10, 12, 16)
    wheel_r = np.hypot(px - 0.40, py + 0.30)
    wheel = on_dash & (wheel_r > 0.15) & (wheel_r < 0.19)
    color[wheel] = (20, 20, 22)
    vents = on_dash & (np.abs(np.abs(px) - 0.62) < 0.08) & (np.abs(py + 0.17) < 0.03)
    color[vents] = (18, 18, 20)
    accent = on_dash & (np.abs(py + 0.075) < 0.006)
    color[accent] = c['accent']

    # 光照：顶上天窗方向的漫射光 + 距离衰减 + 一点噪声
    light = np.array([0.2, 0.9, 0.35])
    light /= np.linalg.norm(light)
    is_window = np.all(normal == 0, axis=-1)
    shade = 0.78 + 0.42 * np.clip((normal @ light), 0, 1)
    shade = np.where(is_window, 1.0, shade * np.clip(1.25 - 0.18 * best, 0.7, 1.15))
    rng = np.random.default_rng(1)
    noise = rng.normal(0, 3.0, color.shape[:2])[..., None]
    img = np.clip(color * shade[..., None] + noise, 0, 255).astype(np.uint8)
    return Image.fromarray(img)


def label(img, text):
    d = ImageDraw.Draw(img)
    try:
        font = ImageFont.truetype('DejaVuSans-Bold.ttf', max(12, W // 120))
    except OSError:
        font = ImageFont.load_default()
    for x in (W * 0.02, W * 0.52):  # 两处，任何方向看都能看到一处
        box = d.textbbox((0, 0), text, font=font)
        pad = W // 300
        d.rounded_rectangle((x, H * 0.90, x + box[2] + 2 * pad, H * 0.90 + box[3] + 2 * pad), pad, fill=(0, 0, 0))
        d.text((x + pad, H * 0.90 + pad), text, fill=(255, 255, 255), font=font)
    return img


def main():
    out = Path(sys.argv[1])
    for car, c in CARS.items():
        for view, eye in c['views'].items():
            path = out / car / f'pano-{view}.jpg'
            path.parent.mkdir(parents=True, exist_ok=True)
            label(render(c, eye), 'SAMPLE - generated, not a real photo').save(path, quality=82)
            print(path)


if __name__ == '__main__':
    main()
