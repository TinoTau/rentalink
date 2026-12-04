"""一辆车的所有车内拍摄 → 可以在车里走动的漫游。

输入每段拍摄选好的一帧（analyze 的候选帧）+ AI 给的车头方向、拍摄者范围、所在区域（前排 / 第二排 / ...）。
步骤：
1. 两两找同名点：求相对旋转（本质矩阵，换几个随机种子取最好的）。
2. 按车身线条转正（level.car_frame）；线条少、转不准的那段，用和它对得上的另一段换算过来再微调。
3. 去掉拍摄者：人像分割找出车窗外的人，用补图模型按周围补上（erase.py）；人太大补不好的原样保留并提示补拍
   （person_left），补过的提示车主看一眼（erased）。统一色调。
4. 旋转已知后，两两求平移方向，再合成每段的位置（pose）。
   车里左右对称（两边的座椅长得一样），同名点常把左边配到右边，算出来像是横着挪了一下。
   所以每段先按区域和从哪边车窗伸进来（拍摄者在哪边）放一个大概位置（模板），
   和模板方向差太多的平移方向不用；合成时模板作为很弱的约束：定尺度，连不上的拍摄也有个合理位置。
5. 每段估深度（depth），用深度把位置的尺度定下来（和深度同一个单位）。
输出每个机位：转正后的全景、深度图（2048×1024 PNG，毫米，红 = 高 8 位、绿 = 低 8 位，交界贴着照片边缘）、位置（x 右、y 下、z 前）。
"""
import itertools
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

from . import color, depth, erase, level, pose
from .process import box_mask, face_front, wrap

GOOD_FRAME = 0.35  # 对上车身方向的线段占比低于这个，认为单独转正不可靠
MIN_TDIR = 80  # 平移方向至少要这么多对点支持
MAX_EDGE_ERR = 8.0  # 合成位置后，和某条边的方向差超过这么多度就丢掉这条边
ZONE_ORDER = {'front_seats': 0, 'second_row': 1, 'third_row': 2, 'boot': 3}
ROW_Z = {'front_seats': 0.0, 'second_row': -1.0, 'third_row': -1.9, 'boot': -2.6}  # 米，大概值，车头为正
SIDE_X = 0.3  # 从左 / 右车窗伸进来时，镜头离车中线大概多远（米）
MAX_TEMPLATE_ANGLE = 50.0  # 平移方向和模板方向差超过这么多度就不用
PRIOR = 0.15  # 模板约束的权重（相对同名点方向约束）
DEPTH_PER_M = 2.4  # 深度图单位和米的大致比例；没有可用的平移方向定尺度时用


def _tdir(a, b, tol=np.sin(np.radians(0.6))):
    """旋转已知（都在车身坐标里）时求平移方向：返回 (j 相对 i 的方向, 支持的点数, 支持的掩码)。"""
    th = np.radians(np.arange(0, 180.1, 2))
    ph = np.radians(np.arange(-180, 180, 2))
    T = np.array([[np.sin(t) * np.sin(p), np.cos(t), np.sin(t) * np.cos(p)] for t in th for p in ph])
    best_k, best_n = 0, -1
    for start in range(0, len(T), 512):
        Tc = T[start:start + 512]
        res = np.abs(np.einsum('knj,nj->kn', np.cross(Tc[:, None, :], a[None, :, :]), b))
        chi = (b @ Tc.T).T < (a @ Tc.T).T  # 往 t 走，同一个点在 j 里看起来更靠后
        cnt = np.sum((res < tol) & chi, axis=1)
        k = int(np.argmax(cnt))
        if cnt[k] > best_n:
            best_k, best_n = start + k, int(cnt[k])
    t = T[best_k]
    res = np.abs(np.sum(np.cross(t, a) * b, axis=1))
    return t, best_n, (res < tol) & (b @ t < a @ t)


def template(item):
    """按区域和拍摄者在哪边放的大概位置（米，x 右、y 下、z 前）；区域不明为 None。
    拍摄者在左边车窗外 → 镜头靠左；在正后方（尾门）→ 中间。"""
    z = ROW_Z.get(item.get('zone'))
    if z is None:
        return None
    x = 0.0
    b, ws = item.get('person'), item.get('windscreenYaw')
    if b and ws is not None:
        centre = wrap(b[0] + ((b[1] - b[0]) % 360) / 2 - float(ws))
        if 30 < abs(centre) < 150:
            x = SIDE_X * np.sign(centre)
    return np.array([x, 0.0, z])


ROWS = ('front_seats', 'second_row', 'third_row')
PAIR_MIN = 200  # 左右两段至少这么多对同名点才算同一排的一对
PAIR_RATIO = 1.2  # 而且要比和别的段的多这么多倍
# 实测（Vellfire 2026-11-29）：同一排左右 347、466 对，不同排 161–198 对；（2026-12-04）前排左右 233 对、和别的段最多 187 对，第二排 445 对


def _side(item):
    """拍摄者站在哪边车窗外（陀螺仪算的，可靠）：left / right；尾门（正后方）或不知道为 None。"""
    b, ws = item.get('person'), item.get('windscreenYaw')
    if not b or ws is None:
        return None
    centre = wrap(b[0] + ((b[1] - b[0]) % 360) / 2 - float(ws))
    return None if abs(centre) > 135 else ('left' if centre < 0 else 'right')


FRONT_TOP = 25.0  # 正前方亮的窗外能一直看到这么高（度）就是前排


def windscreen_top(eq) -> float:
    """车头正前方（±12°）亮的窗外最高能看到多高（俯仰角，度）。
    前排离前挡风玻璃很近，抬头 40–50° 还是窗外；第二排隔着前排座椅，只有水平线附近一小条；第三排、尾门更低。
    （2026-12-04 实测：前排 41°、51°，第二排 6°，尾门 1°。）AI 数「前面隔着几排座椅」常数错，这个不会。"""
    h, w = eq.shape[:2]
    x0, x1 = int((180 - 12) / 360 * w), int((180 + 12) / 360 * w)
    value = np.median(eq[:, x0:x1].max(axis=2).astype(np.float32), axis=1)
    pitch = 90 - (np.arange(h) + 0.5) / h * 180
    bright = (value > 200) & (pitch > -5) & (pitch < 70)
    run = np.convolve(bright.astype(int), np.ones(max(3, h // 180)), 'same') >= max(3, h // 180)
    return float(pitch[run].max()) if run.any() else -90.0


def assign_rows(items, inliers, log=print):
    """核对各段在哪一排（AI 逐段数「前面隔着几排座椅」，单看一段常差一排，而且每次判的不一定一样）。
    同一排左右两个车窗拍的两段，看到的几乎是同一片内饰，同名点比和别的排多得多：
    左右互为同名点最多、且明显多于其他段的两段配成一对，同一对在同一排。
    再给每一对（没配上的单独算）分一排：同一侧的段不能在同一排（每个车窗一段），
    在满足这个的分法里取几帧 AI 判读票数加起来最多的；同分时取改动最少的；还分不出就不改，提醒车主确认。
    车主手动改过的段（zoneFixed）不动。直接改 items 里的 zone，返回提醒代码 zone_moved / zone_conflict。"""
    side = {it['id']: _side(it) for it in items}
    rowed = [it for it in items if side[it['id']] is not None and it.get('zone') in ROWS]
    left = [it['id'] for it in rowed if side[it['id']] == 'left']
    right = [it['id'] for it in rowed if side[it['id']] == 'right']

    def n(a, b):
        return inliers.get((a, b)) or inliers.get((b, a)) or 0

    def best(k, others):
        ranked = sorted(others, key=lambda o: -n(k, o))
        if not ranked or n(k, ranked[0]) < PAIR_MIN:
            return None
        if len(ranked) > 1 and n(k, ranked[0]) < PAIR_RATIO * n(k, ranked[1]):
            return None
        return ranked[0]

    by_id = {it['id']: it for it in rowed}
    groups, used = [], set()
    for L in left:
        R = best(L, right)
        fixed = {by_id[k]['zone'] for k in (L, R) if R and by_id[k].get('zoneFixed')}
        if R and best(R, left) == L and len(fixed) <= 1:
            groups.append([L, R])
            used |= {L, R}
            log(f'row pair {L}+{R} n={n(L, R)}')
    groups += [[k] for k in left + right if k not in used]

    def votes(k, row):
        return (by_id[k].get('zoneVotes') or {by_id[k]['zone']: 1}).get(row, 0)

    options = []
    for rows in itertools.product(ROWS, repeat=len(groups)):
        ok = all(not (rows[a] == rows[b] and {side[k] for k in groups[a]} & {side[k] for k in groups[b]})
                 for a, b in itertools.combinations(range(len(groups)), 2))
        ok = ok and all(by_id[k]['zone'] == rows[g] for g, grp in enumerate(groups) for k in grp if by_id[k].get('zoneFixed'))
        if ok:
            score = sum(votes(k, rows[g]) for g, grp in enumerate(groups) for k in grp)
            changes = sum(by_id[k]['zone'] != rows[g] for g, grp in enumerate(groups) for k in grp)
            options.append((-score, changes, rows))
    if not options:
        return []
    options.sort(key=lambda o: o[:2])
    top = [o for o in options if o[:2] == options[0][:2]]
    warnings = []
    for g, grp in enumerate(groups):
        choices = {o[2][g] for o in top}
        for k in grp:
            if len(choices) > 1:
                if by_id[k]['zone'] not in choices or len(top) > 1:
                    warnings.append(f'zone_conflict:{k}')
            elif by_id[k]['zone'] != top[0][2][g]:
                log(f'row {k}: {by_id[k]["zone"]} -> {top[0][2][g]}')
                by_id[k]['zone'] = top[0][2][g]
                warnings.append(f'zone_moved:{k}')
    return warnings


def _plausible(ti, tj, t):
    """平移方向和模板对得上吗。只看前后（排）：左右是从拍摄者位置估的，不太准。
    不同排：方向要大致朝前 / 朝后（和纯前后方向差不超过 MAX_TEMPLATE_ANGLE）；同一排：不能主要是前后方向。"""
    if ti is None or tj is None:
        return True
    dz = tj[2] - ti[2]
    lim = np.cos(np.radians(MAX_TEMPLATE_ANGLE))
    if abs(dz) < 0.2:
        return abs(t[2]) <= lim
    return t[2] * np.sign(dz) >= lim


def _depth_at(dmap, d):
    h, w = dmap.shape
    x, y = level._eq_coords(d, w, h)
    return cv2.remap(dmap, x.astype(np.float32)[None], y.astype(np.float32)[None], cv2.INTER_LINEAR,
                     borderMode=cv2.BORDER_WRAP)[0]


def _positions(ids, edges, tmpl=None):
    """edges：[(i, j, 方向 j-i, 权重)]。tmpl：{id: 模板位置}。
    有模板时：方向约束 + 弱的模板约束，所有有模板的点都有位置（单位：米）。
    没有模板时：固定第一个点在原点、最强的边长度 1，最小二乘；连不上的不在里面。"""
    tmpl = {k: v for k, v in (tmpl or {}).items() if v is not None}
    if tmpl:
        k = {x: m for m, x in enumerate(ids)}
        n = 3 * len(ids)
        top = max((e[3] for e in edges), default=1)
        rows, rhs = [], []
        for i, j, d, wgt in edges:
            S = np.array([[0, -d[2], d[1]], [d[2], 0, -d[0]], [-d[1], d[0], 0]]) * np.sqrt(wgt / top)
            r = np.zeros((3, n))
            r[:, 3 * k[j]:3 * k[j] + 3] = S
            r[:, 3 * k[i]:3 * k[i] + 3] = -S
            rows.append(r)
            rhs.append(np.zeros(3))
        for x, v in tmpl.items():
            r = np.zeros((3, n))
            r[:, 3 * k[x]:3 * k[x] + 3] = np.eye(3) * PRIOR
            rows.append(r)
            rhs.append(v * PRIOR)
        p = np.linalg.lstsq(np.vstack(rows), np.concatenate(rhs), rcond=None)[0].reshape(-1, 3)
        reach, frontier = set(tmpl), list(tmpl)
        while frontier:
            x = frontier.pop()
            for i, j, _, _ in edges:
                for a, b in ((i, j), (j, i)):
                    if a == x and b not in reach:
                        reach.add(b)
                        frontier.append(b)
        return {x: p[k[x]] for x in ids if x in reach}  # 没有模板、也连不到有模板的点的解不出来
    # 只解和第一个点连通的部分
    linked, frontier = {ids[0]}, [ids[0]]
    while frontier:
        x = frontier.pop()
        for i, j, _, _ in edges:
            for a, b in ((i, j), (j, i)):
                if a == x and b not in linked:
                    linked.add(b)
                    frontier.append(b)
    use = [e for e in edges if e[0] in linked and e[1] in linked]
    if len(linked) < 2 or not use:
        return {ids[0]: np.zeros(3)}
    k = {x: m for m, x in enumerate(sorted(linked, key=ids.index))}
    n = 3 * len(k)
    rows, rhs = [], []
    for i, j, d, wgt in use:
        S = np.array([[0, -d[2], d[1]], [d[2], 0, -d[0]], [-d[1], d[0], 0]]) * np.sqrt(wgt)
        r = np.zeros((3, n))
        r[:, 3 * k[j]:3 * k[j] + 3] = S
        r[:, 3 * k[i]:3 * k[i] + 3] = -S
        rows.append(r)
        rhs.append(np.zeros(3))
    r = np.zeros((3, n))
    r[:, 3 * k[ids[0]]:3 * k[ids[0]] + 3] = np.eye(3) * 100
    rows.append(r)
    rhs.append(np.zeros(3))
    i, j, d, _ = max(use, key=lambda e: e[3])
    r = np.zeros((1, n))
    r[0, 3 * k[j]:3 * k[j] + 3] = d * 100
    r[0, 3 * k[i]:3 * k[i] + 3] = -d * 100
    rows.append(r)
    rhs.append(np.array([100.0]))
    p = np.linalg.lstsq(np.vstack(rows), np.concatenate(rhs), rcond=None)[0].reshape(-1, 3)
    return {x: p[k[x]] for x in k}


def _edge_error(p, e):
    i, j, d, _ = e
    v = p[j] - p[i]
    return np.degrees(np.arccos(np.clip(v @ d / (np.linalg.norm(v) + 1e-9), -1, 1)))


def _centre_yaw(mask):
    """掩码（转正后的全景坐标）中心的方位角（度，车头 0、右为正）：按方向向量平均，跨过 ±180° 也对。"""
    h, w = mask.shape
    col = mask.sum(axis=0)
    if col.sum() <= 0:
        return None
    ang = (np.arange(w) + 0.5) / w * 2 * np.pi - np.pi
    return round(float(np.degrees(np.arctan2((col * np.sin(ang)).sum(), (col * np.cos(ang)).sum()))), 1)


def save_depth(dmap, path):
    mm = np.clip(np.round(dmap * 1000), 0, 65535).astype(np.uint16)
    rgb = np.zeros((*mm.shape, 3), np.uint8)
    rgb[..., 0] = mm >> 8
    rgb[..., 1] = mm & 255
    Image.fromarray(rgb).save(path, optimize=True)


def build(request: dict, log=lambda *_: None) -> dict:
    """request：{items: [{id, image, windscreenYaw, person, zone, zoneVotes?, zoneFixed?}], outDir, suffix}。
    zoneVotes：几帧里 AI 各判成哪一排；zoneFixed：车主手动改过，核对时不动。返回的每个机位带核对后的 zone。
    返回 {nodes: [{id, file, depth, position, method, zone}], warnings: [代码]}。"""
    items = request['items']
    out = Path(request['outDir'])
    out.mkdir(parents=True, exist_ok=True)
    suffix = request['suffix']
    ids = [it['id'] for it in items]
    by_id = {it['id']: it for it in items}
    warnings = []

    def shot(it):
        return {'image': it['image'], 'windscreenYaw': it['windscreenYaw'], 'person': it.get('person')}

    # 1. 原始帧（按 AI 给的前挡风方向转到车头朝前）和拍摄者范围
    log('load')
    raw, person = {}, {}
    for it in items:
        ws = float(it['windscreenYaw'])
        raw[it['id']] = face_front(np.asarray(Image.open(it['image']).convert('RGB')), ws)
        b = it.get('person')
        if b:
            person[it['id']] = [wrap(b[0] - ws), wrap(b[1] - ws), b[2], b[3]]

    # 2. 同名点（拍摄者的范围不要）和两两的相对旋转
    log('features')
    feats = {}
    for k in ids:
        mask = box_mask(raw[k].shape[1], raw[k].shape[0], person[k], expand=8) > 0.01 if k in person else None
        feats[k] = pose.features(raw[k], mask)
    matches, rel, matched = {}, {}, {}
    for i, j in itertools.combinations(ids, 2):
        a, b = pose.match(feats[i], feats[j])
        matched[(i, j)] = len(a)
        matches[(i, j)] = pose.raw_matches(feats[i], feats[j])
        r = pose.relative(a, b) if len(a) >= 20 else None
        if r is not None:
            rel[(i, j)] = r

    # 2b. 前排看正前方能看到很高的前挡风（windscreen_top），这比 AI 的票数可靠：前排的票加重，不是前排的去掉前排的票
    for it in items:
        if it.get('zoneFixed'):
            continue
        top = windscreen_top(raw[it['id']])
        votes = dict(it.get('zoneVotes') or {it.get('zone'): 1})
        if top >= FRONT_TOP:
            votes['front_seats'] = votes.get('front_seats', 0) + 5
            it['zone'] = 'front_seats' if it.get('zone') in ROWS else it.get('zone')
        else:
            votes.pop('front_seats', None)
            if it.get('zone') == 'front_seats':
                it['zone'] = max(votes, key=votes.get) if votes else 'second_row'
        it['zoneVotes'] = votes
        log(f'windscreen top {it["id"][:6]} {top:.0f}° -> {it["zone"]}')

    # 2c. 核对每段在哪一排（左右成对、每个车窗一段），后面去拍摄者、定位置都按核对后的排
    warnings += assign_rows(items, matched, log)

    # 3. 按车身转正（用原始帧）
    log('level')
    small = {k: cv2.resize(raw[k], (2048, 1024), interpolation=cv2.INTER_AREA) for k in ids}
    frames = {k: level.car_frame(small[k]) for k in ids}
    good = {k for k, (_, info) in frames.items() if info['aligned'] >= GOOD_FRAME}
    if not good:
        good = {max(ids, key=lambda k: frames[k][1]['aligned'])}
    for k in ids:
        if k in good:
            continue
        # 找和它对得上（内点最多）的、已经转好的一段，换算过来再微调
        options = []
        for (i, j), (R, _, n, _) in rel.items():
            if j == k and i in good:
                options.append((n, R @ frames[i][0]))
            elif i == k and j in good:
                options.append((n, R.T @ frames[j][0]))
        if options:
            init = max(options, key=lambda o: o[0])[1]
            frames[k] = level.car_frame(small[k], init, 4.0)
    A = {k: frames[k][0] for k in ids}
    leveled = {k: level.apply(raw[k], A[k]) for k in ids}

    # 4. 去掉拍摄者（erase.py）：找出车窗外的人，用周围的画面补上。不再用同一排另一段的画面去盖：
    #    两段相机相距约一米，车里的东西离相机很近，同一个方向在另一段里是完全不同的东西，盖上去一定错位（2026-12-05 实测）。
    #    人太大（从尾门拍、人站在镜头旁边）补不好，原样保留，提示补拍。
    log('erase')
    methods, person_yaw = {}, {}
    for it in items:
        k = it['id']
        if k not in person:
            methods[k] = None
            continue
        h, w = leveled[k].shape[:2]
        person_yaw[k] = _centre_yaw(level.apply(box_mask(w, h, person[k]), A[k]))
        if _side(it) is None:  # 从尾门伸进来：人就站在镜头后面，占了大半个画面，补不好
            methods[k] = 'none'
            warnings.append(f'person_left:{k}')
            continue
        erased, area = erase.erase(raw[k], person[k])
        if area == 0:
            methods[k] = None
        elif area > erase.MAX_AREA:
            methods[k] = 'none'
            warnings.append(f'person_left:{k}')
        else:
            methods[k] = 'erased'
            leveled[k] = level.apply(erased, A[k])
            warnings.append(f'erased:{k}')
    for k, img in zip(ids, color.harmonize([leveled[k] for k in ids])):
        leveled[k] = img

    # 4. 位置：旋转已知，两两求平移方向（j 相对 i）
    log('pose')
    tmpl = {k: template(by_id[k]) for k in ids}
    edges, support = [], {}
    for (i, j), (ma, mb) in matches.items():
        a, b = ma @ A[i], mb @ A[j]
        if len(a) < 20:
            continue
        t, n, inl = _tdir(a, b)
        ok = n >= MIN_TDIR and _plausible(tmpl[i], tmpl[j], t)
        log(f'edge {i[:6]}-{j[:6]} n={n} t={np.round(t, 2)} {"ok" if ok else "dropped"}')
        if ok:
            edges.append((i, j, t, n))
            support[(i, j)] = (a[inl], b[inl])
    p = _positions(ids, edges, tmpl)
    while True:  # 一次丢掉误差最大、且丢了不会让某段连不上的那条边
        bad = sorted((e for e in edges if e[0] in p and e[1] in p and _edge_error(p, e) > MAX_EDGE_ERR),
                     key=lambda e: -_edge_error(p, e))
        drop = next((e for e in bad if len(_positions(ids, [x for x in edges if x is not e], tmpl)) == len(p)), None)
        if drop is None:
            break
        edges.remove(drop)
        p = _positions(ids, edges, tmpl)
    connected = {e[0] for e in edges} | {e[1] for e in edges}

    # 5. 深度，并用深度定尺度
    log('depth')
    dmaps = {k: depth.estimate(cv2.resize(leveled[k], (2048, 1024), interpolation=cv2.INTER_AREA)) for k in ids}
    lengths = []
    for i, j, d, _ in edges:
        if i in p and j in p and (i, j) in support:
            a, b = support[(i, j)]
            L = np.median(np.sum((_depth_at(dmaps[i], a)[:, None] * a - _depth_at(dmaps[j], b)[:, None] * b) * d, axis=1))
            unit = np.linalg.norm(p[j] - p[i])
            if L > 0 and unit > 1e-6:
                lengths.append(L / unit)
    has_tmpl = any(v is not None for v in tmpl.values())
    scale = float(np.median(lengths)) if lengths else (DEPTH_PER_M if has_tmpl else 1.0)
    p = {k: v * scale for k, v in p.items()}

    # 和别的拍摄都对不上的：位置只是按区域估的
    for k in ids:
        if k in p:
            if has_tmpl and k not in connected and len(ids) > 1:
                warnings.append(f'unplaced:{k}')
            continue
        warnings.append(f'unplaced:{k}')
        same = [p[o] for o in ids if o in p and by_id[o].get('zone') == by_id[k].get('zone')]
        if same:
            p[k] = np.mean(same, axis=0) + np.array([0.3, 0, 0])
        else:
            front = [v for o, v in p.items()]
            base = np.mean(front, axis=0) if front else np.zeros(3)
            p[k] = base + np.array([0, 0, -2.5 * ZONE_ORDER.get(by_id[k].get('zone'), 1)])

    nodes = []
    for k in ids:
        name = f'{k}-{suffix}.jpg'
        dname = f'{k}-{suffix}-depth.png'
        Image.fromarray(leveled[k]).save(out / name, quality=88)
        save_depth(depth.refine(dmaps[k], leveled[k]), out / dname)
        nodes.append({'id': k, 'file': name, 'depth': dname, 'position': [round(float(x), 4) for x in p[k]],
                      'method': methods[k], 'zone': by_id[k].get('zone'), 'frame': frames[k][1],
                      'personYaw': person_yaw.get(k)})
    return {'nodes': nodes, 'warnings': warnings}
