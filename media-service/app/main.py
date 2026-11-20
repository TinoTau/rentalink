"""Rentalink 媒体服务：车内全景视频上传、后台生成车内漫游。

启动：uvicorn app.main:app --host 0.0.0.0 --port 8010（在 media-service 目录下）
前端开发服务器把 /api/tour 和 /media 代理到这里。
"""
import shutil
from contextlib import asynccontextmanager

from fastapi import FastAPI, HTTPException, UploadFile
from fastapi.responses import FileResponse

from . import jobs, store

MAX_UPLOAD_BYTES = 8 * 1024 ** 3  # 8 GB
ALLOWED = ('.insv',)


@asynccontextmanager
async def lifespan(_app):
    (store.ROOT / 'cars').mkdir(parents=True, exist_ok=True)
    jobs.start()
    yield


app = FastAPI(title='Rentalink media service', lifespan=lifespan)


def _car(car_id: str):
    try:
        return store.car_dir(car_id)
    except ValueError as e:
        raise HTTPException(400, str(e))


@app.get('/api/tour/{car_id}')
def get_tour(car_id: str):
    d = _car(car_id)
    t = store.read_json(d / 'tour' / 'tour.json', {'version': 0, 'nodes': [], 'building': False, 'error': '', 'missing': []})
    return {**t, 'uploads': store.list_uploads(car_id), 'busy': jobs.is_busy(car_id)}


@app.post('/api/tour/{car_id}/uploads')
def upload(car_id: str, file: UploadFile):
    _car(car_id)
    name = file.filename or 'video.insv'
    if not name.lower().endswith(ALLOWED):
        raise HTTPException(400, '请上传 Insta360 相机里的原始 .insv 文件（文件名以 _00_ 开头的那个）')
    meta = store.new_upload(car_id, name)
    d = store.uploads_dir(car_id) / meta['id']
    part = d / 'source.insv.part'
    size = 0
    try:
        with part.open('wb') as f:
            while chunk := file.file.read(8 * 1024 * 1024):
                size += len(chunk)
                if size > MAX_UPLOAD_BYTES:
                    raise HTTPException(413, '文件超过 8 GB')
                f.write(chunk)
    except BaseException:
        shutil.rmtree(d, ignore_errors=True)
        raise
    part.rename(d / 'source.insv')
    meta = store.update_upload(car_id, meta['id'], status='queued', size=size)
    jobs.enqueue_analyze(car_id, meta['id'])
    return meta


@app.delete('/api/tour/{car_id}/uploads/{upload_id}')
def delete_upload(car_id: str, upload_id: str):
    d = store.uploads_dir(car_id) / upload_id
    if not d.exists() or not upload_id.isalnum():
        raise HTTPException(404, '没有这个上传')
    meta = store.read_json(d / 'meta.json', {})
    if meta.get('status') == 'processing':
        raise HTTPException(409, '正在处理，处理完再删除')
    shutil.rmtree(d)
    jobs.enqueue_rebuild(car_id)
    return {'ok': True}


@app.get('/media/{car_id}/tour/{name}')
def tour_image(car_id: str, name: str):
    """只公开生成好的漫游图片；原始上传不对外。"""
    path = _car(car_id) / 'tour' / name
    if not name.endswith('.jpg') or '/' in name or '\\' in name or not path.exists():
        raise HTTPException(404)
    return FileResponse(path, media_type='image/jpeg', headers={'Cache-Control': 'public, max-age=31536000, immutable'})
