"""后台任务：一个工作线程按顺序处理。

- analyze：处理一个上传（拼接、挑候选帧、AI 判读），完成后自动排一个 rebuild
- rebuild：用这台车所有处理完的上传重新生成漫游（每个位置选最好的一帧、统一修图）
"""
import queue
import threading
import time
import traceback

from PIL import Image

from . import store
from .pano import color, tour

_q: queue.Queue = queue.Queue()


def enqueue_analyze(car_id: str, upload_id: str):
    _q.put(('analyze', car_id, upload_id))


def enqueue_rebuild(car_id: str):
    _q.put(('rebuild', car_id, None))


def start():
    """启动工作线程；上次没处理完的上传重新排队。"""
    root = store.ROOT / 'cars'
    if root.exists():
        for car in root.iterdir():
            for u in store.list_uploads(car.name):
                if u['status'] in ('queued', 'processing'):
                    store.update_upload(car.name, u['id'], status='queued', stage='', error='')
                    enqueue_analyze(car.name, u['id'])
    threading.Thread(target=_run, daemon=True, name='tour-worker').start()


def _run():
    while True:
        kind, car_id, upload_id = _q.get()
        try:
            if kind == 'analyze':
                _analyze(car_id, upload_id)
            else:
                rebuild(car_id)
        except Exception:  # 一个任务失败不影响后面的任务；失败原因已写进 meta / tour.json
            traceback.print_exc()


def _analyze(car_id, upload_id):
    d = store.uploads_dir(car_id) / upload_id
    if not d.exists():  # 排队期间被删掉了
        return
    store.update_upload(car_id, upload_id, status='processing', stage='stitching', done=0, total=0, error='')

    def progress(stage, done, total):
        store.update_upload(car_id, upload_id, stage=stage, done=done, total=total)

    try:
        cands = tour.analyze(d, progress)
    except Exception as e:
        store.update_upload(car_id, upload_id, status='failed', stage='', error=str(e))
        raise
    zones = sorted({c['zone'] for c in cands if tour.usable(c)}, key=lambda z: tour.ZONE_ORDER.index(z))
    store.update_upload(car_id, upload_id, status='done', stage='', done=len(cands), total=len(cands),
                        zones=zones, candidates=len(cands))
    rebuild(car_id)


def rebuild(car_id: str):
    tdir = store.tour_dir(car_id)
    state = store.read_json(tdir / 'tour.json', {'nodes': [], 'version': 0})
    store.write_json(tdir / 'tour.json', {**state, 'building': True, 'error': ''})
    try:
        pool = []
        for u in store.list_uploads(car_id):
            if u['status'] != 'done':
                continue
            d = store.uploads_dir(car_id) / u['id']
            for c in store.read_json(d / 'candidates.json', []):
                pool.append({**c, 'upload_id': u['id'], 'upload_seq': u['seq'], 'upload_dir': str(d)})
        chosen = tour.choose(pool)
        refs = [tour.render(c, 1536, 768) for c in tour.references(pool)]
        images = color.harmonize([tour.render(c) for c in chosen], refs)
        version = state.get('version', 0) + 1
        nodes = []
        for i, (c, img) in enumerate(zip(chosen, images)):
            name = f"{c['zone']}-v{version}.jpg"
            Image.fromarray(img).save(tdir / name, quality=86)
            links = []
            if i + 1 < len(chosen):
                links.append({'to': chosen[i + 1]['zone'], 'yaw': 0, 'label': f"往前走到{tour.ZONE_LABEL[chosen[i + 1]['zone']]}"})
            if i > 0:
                links.append({'to': chosen[i - 1]['zone'], 'yaw': 180, 'label': f"往后走到{tour.ZONE_LABEL[chosen[i - 1]['zone']]}"})
            nodes.append({'id': c['zone'], 'label': tour.ZONE_LABEL[c['zone']], 'src': f'/media/{car_id}/tour/{name}',
                          'links': links, 'uploadId': c['upload_id'], 'time': c['time'],
                          'personOrHand': c['person_or_hand'],
                          'lowLight': color.exposure_badness(c['exposure']) > 0.08})
        for old in tdir.glob('*.jpg'):  # 清掉上一版的图
            if old.name not in {n['src'].rsplit('/', 1)[1] for n in nodes}:
                old.unlink()
        missing = [tour.ZONE_LABEL[z] for z in ('third_row', 'second_row', 'front_seats') if z not in {n['id'] for n in nodes}]
        store.write_json(tdir / 'tour.json', {'version': version, 'updatedAt': time.time(), 'building': False,
                                              'error': '', 'nodes': nodes, 'missing': missing})
    except Exception as e:
        store.write_json(tdir / 'tour.json', {**state, 'building': False, 'error': f'生成漫游失败：{e}'})
        raise


def is_busy(car_id: str) -> bool:
    return any(u['status'] in ('uploading', 'queued', 'processing') for u in store.list_uploads(car_id))

