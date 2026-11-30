import { lazy, Suspense, useEffect, useRef, useState, type ChangeEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { ownerApi } from '../../api/owner'
import { PageHeader } from '../../components/PageHeader'
import { useLang, type T } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import type { TourCapture } from '../../types'
import type { WalkFocus } from '../../components/WalkViewer'

// 车内漫游用 three.js，体积大，用到时再加载
const WalkViewer = lazy(() => import('../../components/WalkViewer').then((m) => ({ default: m.WalkViewer })))

// 车内全景：每个车窗拍一段 Insta360 原始视频，一起上传（逐段传）。后台逐段处理，AI 认出拍的是哪个位置；
// 所有段处理完后自动生成可以在车里走动的漫游。不满意的那段删掉、重拍再传就行。
export function OwnerTourPage() {
  const carId = useParams().carId ?? ''
  const { t } = useLang()
  const { data: state, error, reload, set } = useLoad(() => ownerApi.tour(carId), [carId])
  const [uploading, setUploading] = useState<{ name: string; index: number; total: number; ratio: number } | null>(null)
  const [uploadError, setUploadError] = useState('')
  const [focus, setFocus] = useState<WalkFocus>()
  const viewer = useRef<HTMLDivElement>(null)

  // 有视频在处理、或正在生成漫游时，每 4 秒刷新一次。
  const working = !!state && (state.busy || state.building)
  useEffect(() => {
    if (!working) return
    const timer = window.setInterval(reload, 4000)
    return () => window.clearInterval(timer)
  }, [working, reload])

  const upload = async (e: ChangeEvent<HTMLInputElement>) => {
    const chosen = [...(e.target.files ?? [])]
    e.target.value = ''
    if (!chosen.length) return
    setUploadError('')
    try {
      for (const [index, file] of chosen.entries()) {
        setUploading({ name: file.name, index, total: chosen.length, ratio: 0 })
        set(await ownerApi.uploadTour(carId, file, (ratio) => setUploading({ name: file.name, index, total: chosen.length, ratio })))
      }
    } catch (err) {
      setUploadError(err instanceof Error ? err.message : String(err))
    } finally {
      setUploading(null)
    }
  }
  const changeZone = async (c: TourCapture, zone: string) => {
    setUploadError('')
    try {
      set(await ownerApi.setTourZone(carId, c.id, zone))
    } catch (err) {
      setUploadError(err instanceof Error ? err.message : String(err))
    }
  }
  const remove = async (c: TourCapture) => {
    if (!window.confirm(t(`删除「${c.fileName}」这段视频？漫游会重新生成。`, `Delete "${c.fileName}"? The walk-through will be rebuilt.`))) return
    try {
      await ownerApi.deleteTour(carId, c.id)
      reload()
    } catch (err) {
      setUploadError(err instanceof Error ? err.message : String(err))
    }
  }

  return (
    <div className="page">
      <PageHeader
        title={t('车内全景', 'Interior panorama')}
        sub={t('每个车窗拍一段，后台自动认出位置、盖掉拍摄者、生成可以走动的漫游', 'One clip per window; positions found, the camera holder removed and a walk-through built automatically')}
        actions={<Link className="chip" to={`/owner/cars/${carId}`}>‹ {t('返回', 'Back')}</Link>}
      />
      <main>
        <section className="card pad">
          <h2>{t('拍摄方法', 'How to shoot')}</h2>
          <ul className="plain hint-list">
            {state?.guide.map((g) => <li key={g}>{g}</li>)}
            <li>{t('上传相机里的原始 .insv 文件（文件名带 _00_），可以一次选多个。', 'Upload the camera\'s original .insv files (the name contains _00_); you can pick several at once.')}</li>
          </ul>
          {state && !state.aiEnabled && <div className="flag warn">{t('还没有配置 AI 密钥，暂时不能处理全景视频（需要 AI 认出拍摄位置和车头方向）。', 'No AI key is set, so clips can\'t be processed yet (AI works out where each was taken and where the front is).')}</div>}
          {uploadError && <div className="flag bad">{uploadError}</div>}
          <div className="bar">
            <label className={`btn upload-btn ${uploading || !state?.aiEnabled ? 'disabled' : ''}`}>
              {uploading
                ? t(`上传中 ${uploading.index + 1}/${uploading.total}：${Math.round(uploading.ratio * 100)}%`, `Uploading ${uploading.index + 1}/${uploading.total}: ${Math.round(uploading.ratio * 100)}%`)
                : t('选择视频上传', 'Choose clips to upload')}
              <input type="file" accept=".insv" multiple hidden disabled={!!uploading || !state?.aiEnabled} onChange={upload} />
            </label>
          </div>
          {uploading && <div className="progress"><span style={{ width: `${uploading.ratio * 100}%` }} /></div>}
        </section>

        {error && <div className="flag bad">{error}</div>}

        {state && state.captures.length > 0 && (
          <section className="card pad">
            <h2>{t(`已上传 ${state.captures.length} 段`, `${state.captures.length} clips`)}</h2>
            <p className="hint">{t('位置是 AI 认的。认错了（比如把第三排认成第二排）直接改，漫游会按改后的位置重新生成。', 'Positions are recognised by the AI. If one is wrong (say the third row shows as the second), change it and the walk-through is rebuilt.')}</p>
            <ul className="plain capture-list">
              {state.captures.map((c) => (
                <li key={c.id}>
                  <div className="sum">
                    <span>{c.fileName}</span>
                    {c.verdict === 'pass' && c.status === 'done' ? (
                      <label className="zone-pick">
                        {t('位置', 'Position')}
                        <select value={c.zoneKey ?? ''} disabled={state.busy || state.building} onChange={(e) => changeZone(c, e.target.value)}>
                          {!c.zoneKey && <option value="">{t('没认出来，请选', 'Not recognised — choose')}</option>}
                          {state.zones.map((z) => <option key={z.key} value={z.key}>{z.label}</option>)}
                        </select>
                      </label>
                    ) : <CaptureBadge c={c} t={t} />}
                  </div>
                  {c.capturedAt && <p className="muted">{t('拍摄于', 'Shot')} {new Date(c.capturedAt).toLocaleString(t('zh-CN', 'en-NZ'), { timeZone: 'Pacific/Auckland' })}</p>}
                  {c.status === 'processing' && <p className="hint">{c.stage}…</p>}
                  {c.error && <div className="flag bad">{c.error}</div>}
                  {c.verdict === 'retake' && (
                    <div className="flag bad">
                      <b>{t('这段用不了，需要重拍：', 'Can\'t use this clip; please reshoot: ')}</b>
                      {c.problems.map((p) => <span key={p.code} className="block">{p.message}</span>)}
                    </div>
                  )}
                  {c.status !== 'processing' && <button className="chip" onClick={() => remove(c)}>{t('删除', 'Delete')}</button>}
                </li>
              ))}
            </ul>
          </section>
        )}

        {state && (
          <section className="card pad">
            <h2>
              {t('效果预览', 'Preview')}{' '}
              {state.busy && <span className="tag">{t('处理视频中…', 'Processing clips…')}</span>}
              {!state.busy && state.building && <span className="tag">{t('正在生成漫游（几分钟）…', 'Building the walk-through (a few minutes)…')}</span>}
            </h2>
            {state.error && <div className="flag bad">{t('生成漫游失败：', 'Couldn\'t build the walk-through: ')}{state.error}</div>}
            {state.warnings.map((w, i) => (
              <div key={i} className={`flag ${w.action === 'reshoot' ? 'bad' : 'warn'} tour-warning`}>
                <span>{w.text}</span>
                {w.nodeId && state.nodes.length > 0 && (
                  <button type="button" className="chip" onClick={() => { setFocus((f) => ({ id: w.nodeId!, yaw: w.yaw ?? null, n: (f?.n ?? 0) + 1 })); viewer.current?.scrollIntoView({ behavior: 'smooth', block: 'center' }) }}>
                    {t('查看', 'View')}
                  </button>
                )}
              </div>
            ))}
            {state.nodes.filter((n) => n.lowLight).map((n) => (
              <div key={n.id} className="flag warn">{t(`「${n.label}」光线偏暗，已轻微调亮。效果不满意可以白天重拍这一段。`, `"${n.label}" was a bit dark and has been brightened slightly. Reshoot it in daylight if you're not happy.`)}</div>
            ))}
            {state.nodes.length > 0
              ? <div ref={viewer}><Suspense fallback={<div className="walk" />}><WalkViewer key={state.version} nodes={state.nodes} focus={focus} /></Suspense></div>
              : <p className="hint">{t('还没有生成。视频处理完后会自动生成，租户在车辆页看到的就是这个效果。', 'Nothing yet. Once the clips are processed the walk-through appears here, exactly as renters will see it.')}</p>}
            {state.nodes.length > 0 && <p className="hint">{t('拍摄者用同一排另一段拍到的真实画面盖掉（不用 AI 画）；按车身转正、车头朝前，并轻微统一亮度和白平衡；车的样子没有做局部修改。', 'The camera holder is covered with real footage from the other clip of the row (nothing painted in by AI); the view is squared to the car and faces forward, and brightness and white balance are lightly matched; the car itself is not retouched.')}</p>}
          </section>
        )}
      </main>
    </div>
  )
}

function CaptureBadge({ c, t }: { c: TourCapture; t: T }) {
  if (c.status === 'queued') return <span className="tag">{t('排队中', 'Queued')}</span>
  if (c.status === 'processing') return <span className="tag">{t('处理中', 'Processing')}</span>
  if (c.status === 'failed') return <span className="tag bad">{t('处理失败', 'Failed')}</span>
  return c.verdict === 'pass' ? <span className="tag ok">{c.zone}</span> : <span className="tag bad">{t('需要重拍', 'Reshoot')}</span>
}
