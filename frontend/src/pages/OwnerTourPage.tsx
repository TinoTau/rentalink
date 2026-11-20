import { useState, type ChangeEvent } from 'react'
import { Link, Navigate, useParams } from 'react-router-dom'
import { PageHeader } from '../components/PageHeader'
import { PanoramaViewer } from '../components/PanoramaViewer'
import { findCar } from '../data/sampleCars'
import { ZONE_LABEL, deleteUpload, tourPanoramas, uploadTourVideo, useTour, type TourUpload } from '../lib/tourApi'

// 车主上传车内全景视频。上传后后台自动拼接、转水平、选机位、修图，车主只看结果；
// 哪个位置效果不好或缺了，就再上传一段补拍。还没有登录，后续加上车主身份校验。
export function OwnerTourPage() {
  const carId = useParams().carId ?? ''
  const car = findCar(carId)
  const { state, error, refresh } = useTour(carId)
  const [progress, setProgress] = useState<number | null>(null)
  const [uploadError, setUploadError] = useState('')
  if (!car) return <Navigate to="/" replace />

  const hasTour = (state?.nodes.length ?? 0) > 0
  const onFile = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return
    setUploadError('')
    setProgress(0)
    try {
      await uploadTourVideo(carId, file, setProgress)
      refresh()
    } catch (err) {
      setUploadError(err instanceof Error ? err.message : String(err))
    } finally {
      setProgress(null)
    }
  }
  const remove = async (u: TourUpload) => {
    try {
      await deleteUpload(carId, u.id)
      refresh()
    } catch (err) {
      setUploadError(err instanceof Error ? err.message : String(err))
    }
  }

  return (
    <div className="page">
      <PageHeader title="车内全景" sub={`${car.name} · 车主上传`} actions={<Link className="chip" to={`/cars/${car.id}`}>‹ 车辆页</Link>} />
      <main>
        <section className="card pad">
          <h2>{hasTour ? '上传补拍视频' : '上传车内全景视频'}</h2>
          <ul className="plain hint-list">
            <li>用 Insta360 X5 录视频，上传相机里的原始 <b>.insv</b> 文件（文件名带 <code>_00_</code>）。</li>
            <li>用自拍杆把相机竖直举在座位头部高度，沿着后备箱 → 第三排 → 第二排 → 前排慢慢走，<b>每个位置停 2–3 秒</b>。</li>
            <li>白天拍，车门关好，人尽量离开画面。</li>
            {hasTour && <li>补拍只需要拍效果不好或缺少的位置，系统会从所有视频里给每个位置挑最好的一帧，并统一调色。</li>}
          </ul>
          <label className={`btn upload-btn ${progress !== null ? 'disabled' : ''}`}>
            {progress !== null ? `上传中 ${Math.round(progress * 100)}%` : hasTour ? '选择补拍视频' : '选择视频'}
            <input type="file" accept=".insv" hidden disabled={progress !== null} onChange={onFile} />
          </label>
          {progress !== null && <div className="progress"><span style={{ width: `${progress * 100}%` }} /></div>}
          {uploadError && <div className="flag bad">{uploadError}</div>}
        </section>

        {error && <div className="flag bad">{error}（请确认 media-service 已启动）</div>}

        {state && state.uploads.length > 0 && (
          <section className="card pad">
            <h2>处理进度</h2>
            {state.uploads.map((u) => (
              <div className="upload-row" key={u.id}>
                <div>
                  <b>{u.seq === 1 ? '第一次拍摄' : `补拍 ${u.seq - 1}`}</b> <span className="muted">{u.filename}</span>
                  <div className="meta">
                    <span className={`tag ${u.status === 'done' ? 'ok' : ''}`}>{statusText(u)}</span>
                    {u.zones?.map((z) => <span key={z} className="tag">{ZONE_LABEL[z] ?? z}</span>)}
                  </div>
                  {u.status === 'processing' && u.total > 0 && <div className="progress"><span style={{ width: `${(u.done / u.total) * 100}%` }} /></div>}
                  {u.error && <div className="flag bad">{u.error}</div>}
                </div>
                {u.status !== 'processing' && <button className="chip" onClick={() => remove(u)}>删除</button>}
              </div>
            ))}
          </section>
        )}

        {state && (state.building || hasTour || state.error) && (
          <section className="card pad">
            <h2>效果预览 {state.building && <span className="tag">正在生成…</span>}</h2>
            {state.error && <div className="flag bad">{state.error}</div>}
            {state.missing.length > 0 && hasTour && <div className="flag warn">还缺：{state.missing.join('、')}。可以补拍这些位置。</div>}
            {state.nodes.filter((n) => n.lowLight).map((n) => (
              <div key={n.id} className="flag warn">{n.label}光线不理想，已自动调亮调色，暗部细节可能不足，建议白天补拍这个位置。</div>
            ))}
            {state.nodes.filter((n) => n.personOrHand === 'large').map((n) => (
              <div key={n.id} className="flag warn">{n.label}有人或手挡住较多画面，建议补拍。</div>
            ))}
            {hasTour && <PanoramaViewer key={state.version} panoramas={tourPanoramas(state)} />}
            {hasTour && <p className="hint">已自动转水平、对齐车头方向、统一亮度和白平衡。哪个位置不满意，补拍那个位置再上传即可。</p>}
          </section>
        )}
      </main>
    </div>
  )
}

function statusText(u: TourUpload): string {
  switch (u.status) {
    case 'uploading': return '上传中'
    case 'queued': return '排队中'
    case 'processing': return u.stage === 'stitching' ? '拼接全景中' : `AI 判读中 ${u.done}/${u.total}`
    case 'done': return '处理完成'
    case 'failed': return '处理失败'
  }
}
