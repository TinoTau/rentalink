"""两段拍摄之间的同名点和相对旋转。

每两个全景之间找同名特征点（SIFT，在立方体六个面上找），用单位方向向量的本质矩阵（RANSAC 八点法）
求出相对旋转。位置的合成在 build.py 里（旋转已知后单独求平移方向更稳）。

坐标：等距柱状图，x 右、y 下、z 前（和 stitch.py、level.py 一致）。
"""
import cv2
import numpy as np

from .level import _eq_coords, _rot

FACE = 1024
RANSAC_ITERS = 3000
RANSAC_TOL = np.sin(np.radians(0.25))  # 极线误差（弧度量级）
MIN_INLIERS = 60

_FACES = [(0, 0), (0, 90), (0, 180), (0, -90), (-90, 0), (90, 0)]  # (俯仰, 方位)


def features(eq: np.ndarray, mask: np.ndarray | None = None):
    """返回 (方向向量 N×3, 描述子 N×128)。mask：不要的区域（比如拍摄者），等距柱状图大小，>0 表示不要。"""
    h, w = eq.shape[:2]
    f = FACE / 2
    v, u = np.mgrid[0:FACE, 0:FACE].astype(np.float32)
    cam = np.stack([(u - f + 0.5) / f, (v - f + 0.5) / f, np.ones_like(u)], -1)
    sift = cv2.SIFT_create(nfeatures=3000, contrastThreshold=0.02)
    dirs, descs = [], []
    for pitch, yaw in _FACES:
        R = _rot(pitch, yaw, 0)
        d = cam @ R.T
        mx, my = _eq_coords(d / np.linalg.norm(d, axis=-1, keepdims=True), w, h)
        mx, my = mx.astype(np.float32), my.astype(np.float32)
        face = cv2.remap(eq, mx, my, cv2.INTER_LINEAR, borderMode=cv2.BORDER_WRAP)
        fmask = None
        if mask is not None:
            fmask = (cv2.remap(mask.astype(np.uint8), mx, my, cv2.INTER_NEAREST) == 0).astype(np.uint8) * 255
        kp, desc = sift.detectAndCompute(cv2.cvtColor(face, cv2.COLOR_RGB2GRAY), fmask)
        if desc is None:
            continue
        pts = np.array([k.pt for k in kp], np.float32)
        c = np.stack([(pts[:, 0] - f + 0.5) / f, (pts[:, 1] - f + 0.5) / f, np.ones(len(pts))], -1)
        c /= np.linalg.norm(c, axis=-1, keepdims=True)
        dirs.append(c @ R.T)
        descs.append(desc)
    return np.concatenate(dirs), np.concatenate(descs)


def match(fa, fb, ratio=0.75):
    da, xa = fa
    db, xb = fb
    m = cv2.BFMatcher(cv2.NORM_L2).knnMatch(xa, xb, k=2)
    good = [p[0] for p in m if len(p) == 2 and p[0].distance < ratio * p[1].distance]
    ia = np.array([g.queryIdx for g in good], int)
    ib = np.array([g.trainIdx for g in good], int)
    return da[ia], db[ib]


def _essential(a, b):
    A = np.einsum('ni,nj->nij', b, a).reshape(len(a), 9)
    _, _, vt = np.linalg.svd(A)
    E = vt[-1].reshape(3, 3)
    u, s, vt = np.linalg.svd(E)
    return u @ np.diag([1, 1, 0]) @ vt


def _residual(E, a, b):
    """b^T E a，按极线方向归一化后的近似角度误差。"""
    ea = a @ E.T
    etb = b @ E
    num = np.abs(np.sum(b * ea, axis=1))
    return num / np.sqrt(np.sum(ea ** 2, 1) + 1e-12) + num / np.sqrt(np.sum(etb ** 2, 1) + 1e-12)


def _decompose(E, a, b):
    """E → (R, t)，b ≈ R a 的方向 + 平移（b 所在的相机里看 a 的相机在 -t ... ）。取三角化深度为正的解。
    约定：x_b = R x_a + t（a 相机坐标里的点 → b 相机坐标）。"""
    u, _, vt = np.linalg.svd(E)
    if np.linalg.det(u) < 0:
        u = -u
    if np.linalg.det(vt) < 0:
        vt = -vt
    W = np.array([[0, -1, 0], [1, 0, 0], [0, 0, 1]])
    best, best_n = None, -1
    for R in (u @ W @ vt, u @ W.T @ vt):
        for t in (u[:, 2], -u[:, 2]):
            # 解 λb·b = λa·R a + t
            ra = a @ R.T
            M = np.stack([ra, -b], -1)  # n×3×2
            sol = np.array([np.linalg.lstsq(M[i], -t, rcond=None)[0] for i in range(min(len(a), 400))])
            n = np.sum((sol[:, 0] > 0) & (sol[:, 1] > 0))
            if n > best_n:
                best, best_n = (R, t), n
    return best


SEEDS = 4  # 正确匹配只占两三成时，一轮随机抽样常常抽不中：换几个种子各跑一轮，取内点最多的


def relative(a, b, rng=None):
    """a、b：匹配上的方向向量。返回 (R, t, 内点数, 内点掩码)，x_b = R x_a + t，|t| = 1。
    每次调用用自己的随机数（结果不受之前调用的影响），跑 SEEDS 轮取最好的。
    （2026-11-30：两段前排拍摄 347 个匹配、正确的约四分之一，原来只跑一轮、共用一个随机数，生成时没求出来，
    那一段只能靠自己的线段转正，转歪了 17°。）"""
    if rng is not None:
        return _relative(a, b, rng)
    best = None
    for seed in range(SEEDS):
        r = _relative(a, b, np.random.default_rng(seed))
        if r is not None and (best is None or r[2] > best[2]):
            best = r
    return best


def _relative(a, b, rng):
    n = len(a)
    if n < 20:
        return None
    best_in = None
    for _ in range(RANSAC_ITERS):
        idx = rng.choice(n, 8, replace=False)
        E = _essential(a[idx], b[idx])
        inl = _residual(E, a, b) < 2 * RANSAC_TOL
        if best_in is None or inl.sum() > best_in.sum():
            best_in = inl
    if best_in.sum() < MIN_INLIERS:
        return None
    E = _essential(a[best_in], b[best_in])
    inl = _residual(E, a, b) < 2 * RANSAC_TOL
    E = _essential(a[inl], b[inl])
    R, t = _decompose(E, a[inl], b[inl])
    return R, t, int(inl.sum()), inl


def raw_matches(fa, fb, ratio=0.92):
    """宽松的匹配（比值 0.92），留给旋转已知后求平移方向用：错配多，但方向约束下能筛掉。"""
    return match(fa, fb, ratio)
