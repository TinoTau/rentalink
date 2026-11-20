"""车内漫游流水线：全景视频 → 候选帧（转水平 + AI 判读）→ 每个位置选一帧 → 对齐前方。

转水平：读取 .insv 里的加速度计，取该时刻前后 WINDOW 秒的采样，用陀螺仪把它们转回这一帧的相机姿态再平均，
得到重力方向。手在明显加速的时刻（重力误差大）不用。
"""
import json
import subprocess
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image

from . import color, equirect, imu
from .ai import Reviewer

M = np.array([[0, 1, 0], [-1, 0, 0], [0, 0, 1]], float)  # Insta360 X5：IMU 坐标 ← 全景图坐标
W, H = 3072, 1536
WINDOW = 0.3
ERROR_MAX = 0.25  # 重力误差（m/s²）超过这个值，算出的水平不可靠
STEP = 0.25  # 每隔多少秒取一帧候选

ZONE_ORDER = ['boot', 'third_row', 'second_row', 'front_seats']  # 从车尾到车头
ZONE_LABEL = {'boot': '后备箱', 'third_row': '第三排', 'second_row': '第二排', 'front_seats': '前排'}
PERSON_RANK = {'none': 0, 'small': 1, 'large': 2}


def stitch(insv: Path, mp4: Path):
    """把 .insv 里前后两个鱼眼拼成 2:1 全景视频（未转正）。"""
    if mp4.exists():
        return
    tmp = mp4.with_suffix('.part.mp4')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', str(insv), '-filter_complex',
                    '[0:0][0:1]hstack,v360=input=dfisheye:output=e:ih_fov=195:iv_fov=195:w=2880:h=1440,format=yuv420p',
                    '-an', '-c:v', 'libx264', '-crf', '18', str(tmp)], check=True, capture_output=True)
    tmp.rename(mp4)


def check_source(insv: Path):
    """确认是双鱼眼的 Insta360 原始视频（两路视频流），否则报错说明原因。"""
    out = subprocess.run(['ffprobe', '-v', 'error', '-select_streams', 'v', '-show_entries', 'stream=width,height',
                          '-of', 'json', str(insv)], check=True, capture_output=True, text=True).stdout
    streams = json.loads(out).get('streams', [])
    if len(streams) != 2:
        raise ValueError(f'需要 Insta360 相机里的原始 .insv 文件（两路鱼眼视频），这个文件有 {len(streams)} 路视频')


def duration(mp4: Path) -> float:
    out = subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'format=duration', '-of', 'csv=p=0', str(mp4)],
                         check=True, capture_output=True, text=True).stdout
    return float(out)


def frame(mp4: Path, sec: float) -> np.ndarray:
    with tempfile.TemporaryDirectory() as d:
        png = Path(d) / 'f.png'
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-ss', f'{sec:.3f}', '-i', str(mp4), '-frames:v', '1', str(png)],
                       check=True, capture_output=True)
        return np.asarray(Image.open(png).convert('RGB'))


class Gravity:
    def __init__(self, insv: Path):
        self.t, self.g, self.a = imu.load(str(insv))

    def at(self, sec: float):
        """返回（图像坐标系里的「上」方向，重力误差）。重力误差 = 平均加速度大小和 9.81 的差。"""
        idx = np.nonzero((self.t > sec - WINDOW) & (self.t < sec + WINDOW))[0]
        if len(idx) < 10:
            raise ValueError(f'{sec} 秒附近没有足够的 IMU 数据')
        c = int(np.searchsorted(self.t, sec))
        dt = np.diff(self.t, prepend=self.t[0])
        acc = np.zeros(3)
        Q = np.eye(3)
        for k in range(c, idx[-1] + 1):
            if k > c:
                Q = Q @ imu.rotvec_to_mat(self.g[k] * dt[k])
            acc += Q @ self.a[k]
        Q = np.eye(3)
        for k in range(c - 1, idx[0] - 1, -1):
            Q = Q @ imu.rotvec_to_mat(-self.g[k + 1] * dt[k + 1])
            acc += Q @ self.a[k]
        mean = acc / (idx[-1] - idx[0] + 1)
        return M.T @ (mean / np.linalg.norm(mean)), abs(float(np.linalg.norm(mean)) - 9.81)


def levelled(mp4: Path, gravity: Gravity, sec: float, w=W, h=H) -> np.ndarray:
    up, _ = gravity.at(sec)
    return equirect.rotate(frame(mp4, sec), imu.align(np.array([0, 1, 0]), up), w, h)


def face_front(eq: np.ndarray, windscreen_yaw: float) -> np.ndarray:
    return np.roll(eq, int(round(-windscreen_yaw / 360 * eq.shape[1])), axis=1)


def analyze(upload_dir: Path, progress) -> list:
    """处理一个上传：拼接、挑候选帧、AI 判读。结果写入 candidates.json 并返回。
    progress(阶段, 完成数, 总数)。"""
    insv, mp4 = upload_dir / 'source.insv', upload_dir / 'stitched.mp4'
    check_source(insv)
    progress('stitching', 0, 1)
    stitch(insv, mp4)
    gravity = Gravity(insv)
    reviewer = Reviewer(upload_dir / 'ai_results.json')
    times = [round(float(s), 2) for s in np.arange(WINDOW, duration(mp4) - WINDOW, STEP)]
    steady = [(s, gravity.at(s)[1]) for s in times]
    steady = [(s, e) for s, e in steady if e <= ERROR_MAX]
    if not steady:
        raise ValueError('整段视频相机都在晃，算不出水平。请把相机拿稳、慢慢移动，每个位置停 2–3 秒再拍。')
    cands = []
    for i, (sec, err) in enumerate(steady):
        progress('analyzing', i, len(steady))
        img = levelled(mp4, gravity, sec, 1536, 768)
        r = reviewer.review(f'{sec:.2f}', img)
        cands.append({'time': sec, 'error': round(err, 3), 'exposure': round(color.exposure(img), 3), **r})
    (upload_dir / 'candidates.json').write_text(json.dumps(cands, ensure_ascii=False, indent=2), encoding='utf-8')
    return cands


def usable(c) -> bool:
    return c['zone'] in ZONE_ORDER and c['windscreen_yaw'] is not None and not c['blurry'] and c['looks_level']


def choose(pool: list) -> list:
    """pool：[{upload_id, upload_seq, upload_dir, 候选字段...}]。每个位置选一帧，依次比较：
    遮挡最少 → 曝光在合理范围（明显过暗 / 过亮的排后面）→ 后上传的（补拍）优先 → 重力误差小。
    返回从车尾到车头排好的列表。"""
    def key(c):
        bad = color.exposure_badness(c['exposure']) > 0.08
        return (PERSON_RANK[c['person_or_hand']], bad, -c['upload_seq'], c['error'])
    return [min(zc, key=key) for zone in ZONE_ORDER if (zc := [c for c in pool if c['zone'] == zone and usable(c)])]


def references(pool: list) -> list:
    """修图参考：每个位置曝光最好的一帧（和是哪次拍摄无关）。"""
    refs = []
    for zone in ZONE_ORDER:
        zc = [c for c in pool if c['zone'] == zone and usable(c)]
        if zc:
            refs.append(min(zc, key=lambda c: (color.exposure_badness(c['exposure']), PERSON_RANK[c['person_or_hand']])))
    return refs


def render(c, w=W, h=H) -> np.ndarray:
    d = Path(c['upload_dir'])
    gravity = Gravity(d / 'source.insv')
    return face_front(levelled(d / 'stitched.mp4', gravity, c['time'], w, h), float(c['windscreen_yaw']))
