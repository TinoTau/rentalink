"""自动修图：让同一台车的几个机位亮度、白平衡、对比度大致一致。

三格在一小时内拍完，光线基本相同，所以只做轻微调整：只调整体亮度、白平衡、对比度，
不做局部修改（不磨皮、不去划痕或污渍），展示的仍是车的真实样子。

只按车内的像素算统计量：排除车窗外过亮的部分和死黑部分，不让窗外的阳光把车内调暗。

1. 绝对校正（每张图单独做）：灰世界白平衡（不拉满，保留内饰本色）+ 亮度拉到合理范围
2. 相对校正（统一风格）：每张图的亮度 / 色彩的均值和离散度，向「参考」靠拢。
   参考 = 这几格自己的平均。
"""
import numpy as np

WB_STRENGTH = 0.5
TARGET_RANGE = (0.36, 0.52)  # 车内亮度中位数的合理范围（0–1）
STD_LIMITS = (0.85, 1.2)

_TO_YCC = np.array([[0.299, 0.587, 0.114], [-0.168736, -0.331264, 0.5], [0.5, -0.418688, -0.081312]])
_FROM_YCC = np.linalg.inv(_TO_YCC)


def interior_mask(rgb01):
    y = rgb01 @ np.array([0.2126, 0.7152, 0.0722])
    hi = np.percentile(y, 92)  # 最亮的 8% 多半是车窗外
    return (y > 0.04) & (y < min(hi, 0.95)), y


def exposure(img) -> float:
    """车内亮度中位数（0–1），用来比较哪一帧曝光更好。"""
    rgb = img.astype(np.float32) / 255
    mask, y = interior_mask(rgb)
    return float(np.median(y[mask]))


def exposure_badness(median: float) -> float:
    lo, hi = TARGET_RANGE
    return max(0.0, lo - median, median - hi)


def _absolute(rgb):
    mask, y = interior_mask(rgb)
    mean = rgb[mask].mean(0)
    gain = 1 + WB_STRENGTH * (mean.mean() / np.maximum(mean, 1e-3) - 1)
    rgb = np.clip(rgb * gain, 0, 1)
    mask, y = interior_mask(rgb)
    med = float(np.median(y[mask]))
    target = float(np.clip(med, *TARGET_RANGE))
    gamma = float(np.clip(np.log(target) / np.log(min(max(med, 0.02), 0.98)), 0.45, 2.2))
    return rgb ** gamma


def _ycc_stats(rgb):
    mask, _ = interior_mask(rgb)
    ycc = rgb[mask] @ _TO_YCC.T
    return ycc.mean(0), ycc.std(0)


def harmonize(images, references=None):
    """images：要发布的各机位图（uint8 RGB）。references：曝光最好的参考帧（可以小一些）；不给就用 images 自己。
    返回修好的新列表。"""
    if not images:
        return []
    refs = [_absolute(r.astype(np.float32) / 255) for r in (references or images)]
    ref_stats = [_ycc_stats(r) for r in refs]
    ref_mean = np.mean([m for m, _ in ref_stats], axis=0)
    ref_std = np.mean([s for _, s in ref_stats], axis=0)
    out = []
    for im in images:
        rgb = _absolute(im.astype(np.float32) / 255)
        mean, std = _ycc_stats(rgb)
        k = np.clip(ref_std / np.maximum(std, 1e-4), *STD_LIMITS)
        ycc = rgb @ _TO_YCC.T
        ycc = (ycc - mean) * k + ref_mean
        rgb = np.clip(ycc @ _FROM_YCC.T, 0, 1)
        out.append((rgb * 255 + 0.5).astype(np.uint8))
    return out
