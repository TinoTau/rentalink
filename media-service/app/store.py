"""文件存储：每台车一个目录。

storage/cars/<车辆 id>/
  uploads/<上传 id>/source.insv、stitched.mp4、ai_results.json、candidates.json、meta.json
  tour/<机位>-<版本>.jpg、tour.json
"""
import json
import os
import re
import threading
import time
import uuid
from pathlib import Path

ROOT = Path(os.environ.get('RENTALINK_STORAGE', Path(__file__).resolve().parents[1] / 'storage'))
CAR_ID = re.compile(r'^[a-z0-9-]{1,40}$')
_lock = threading.Lock()


def car_dir(car_id: str) -> Path:
    if not CAR_ID.match(car_id):
        raise ValueError(f'车辆 id 不合法：{car_id}')
    return ROOT / 'cars' / car_id


def uploads_dir(car_id: str) -> Path:
    return car_dir(car_id) / 'uploads'


def tour_dir(car_id: str) -> Path:
    return car_dir(car_id) / 'tour'


def read_json(path: Path, default):
    return json.loads(path.read_text(encoding='utf-8')) if path.exists() else default


def write_json(path: Path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix('.tmp')
    tmp.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding='utf-8')
    tmp.replace(path)


def new_upload(car_id: str, filename: str) -> dict:
    with _lock:
        existing = list_uploads(car_id)
        meta = {
            'id': uuid.uuid4().hex[:12],
            'filename': filename,
            'seq': max((u['seq'] for u in existing), default=0) + 1,  # 第几次上传；后上传的是补拍
            'createdAt': time.time(),
            'status': 'uploading',
            'stage': '',
            'done': 0,
            'total': 0,
            'error': '',
        }
        d = uploads_dir(car_id) / meta['id']
        d.mkdir(parents=True)
        write_json(d / 'meta.json', meta)
        return meta


def update_upload(car_id: str, upload_id: str, **fields) -> dict:
    with _lock:
        path = uploads_dir(car_id) / upload_id / 'meta.json'
        meta = read_json(path, None)
        if meta is None:
            raise KeyError(upload_id)
        meta.update(fields)
        write_json(path, meta)
        return meta


def list_uploads(car_id: str) -> list:
    d = uploads_dir(car_id)
    if not d.exists():
        return []
    metas = [read_json(p / 'meta.json', None) for p in d.iterdir() if (p / 'meta.json').exists()]
    return sorted((m for m in metas if m), key=lambda m: m['seq'])
