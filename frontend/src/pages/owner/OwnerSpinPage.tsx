import { useEffect, useRef, useState, type ChangeEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { ownerApi } from '../../api/owner'
import { PageHeader } from '../../components/PageHeader'
import { SpinViewer } from '../../components/SpinViewer'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import { extractFrames, UnsupportedVideoError } from '../../lib/videoFrames'

type Step = { kind: 'extract' | 'upload'; ratio: number } | null

// 车外 360：车主绕车一圈拍视频 → 浏览器在本地抽帧（视频不上传，多大都行）→ 上传这些画面 →
// 后台挑出等角度的 72 张、防抖 → 租户在车辆页左右拖动看一圈。重新上传会替换。
export function OwnerSpinPage() {
  const carId = useParams().carId ?? ''
  const { t } = useLang()
  const { data: state, error, reload, set } = useLoad(() => ownerApi.spin(carId), [carId])
  const [step, setStep] = useState<Step>(null)
  const [problem, setProblem] = useState('')
  const abort = useRef<AbortController | null>(null)

  // 后台处理时每 3 秒刷新
  const building = !!state?.building
  useEffect(() => {
    if (!building) return
    const timer = window.setInterval(reload, 3000)
    return () => window.clearInterval(timer)
  }, [building, reload])
  useEffect(() => () => abort.current?.abort(), [])

  const choose = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return
    setProblem('')
    abort.current = new AbortController()
    try {
      setStep({ kind: 'extract', ratio: 0 })
      const frames = await extractFrames(file, (done, total) => setStep({ kind: 'extract', ratio: done / total }), abort.current.signal)
      setStep({ kind: 'upload', ratio: 0 })
      set(await ownerApi.uploadSpin(carId, frames, (ratio) => setStep({ kind: 'upload', ratio })))
    } catch (err) {
      if (err instanceof DOMException && err.name === 'AbortError') return
      setProblem(err instanceof UnsupportedVideoError
        ? t('这个浏览器打不开这段视频的格式。请换用手机上的 Chrome / Safari 直接选视频，或者在手机相机设置里改成「兼容性最佳」（H.264）再拍。',
          'This browser can\'t open the video\'s format. Pick the video in Chrome or Safari on the phone instead, or set the camera to "Most Compatible" (H.264) and shoot again.')
        : err instanceof Error ? err.message : String(err))
    } finally {
      setStep(null)
    }
  }
  const remove = async () => {
    if (!window.confirm(t('删除车外 360？租户页面将不再显示。', 'Delete the exterior 360? Renters will no longer see it.'))) return
    try {
      set(await ownerApi.deleteSpin(carId))
    } catch (err) {
      setProblem(err instanceof Error ? err.message : String(err))
    }
  }

  const busy = !!step || building
  return (
    <div className="page">
      <PageHeader
        title={t('车外 360°', 'Exterior 360°')}
        sub={t('绕车走一圈拍一段视频，自动做成可以拖动旋转的车外展示', 'Walk once around the car filming; it becomes a drag-to-turn view')}
        actions={<Link className="chip" to={`/owner/cars/${carId}`}>‹ {t('返回', 'Back')}</Link>}
      />
      <main>
        <section className="card pad">
          <h2>{t('拍摄方法', 'How to shoot')}</h2>
          <ul className="plain hint-list">
            {state?.guide.map((g) => <li key={g}>{g}</li>)}
            <li>{t('直接选手机相册里的原视频，多大都可以：视频只在你的手机或电脑上读取，只上传从中挑出的画面（几十 MB）。', 'Pick the original video from your phone, any size: it is read only on your phone or computer, and just the selected frames (tens of MB) are uploaded.')}</li>
          </ul>
          {problem && <div className="flag bad">{problem}</div>}
          <div className="bar">
            <label className={`btn upload-btn ${busy ? 'disabled' : ''}`}>
              {step?.kind === 'extract' ? t(`读取视频 ${Math.round(step.ratio * 100)}%`, `Reading the video ${Math.round(step.ratio * 100)}%`)
                : step?.kind === 'upload' ? t(`上传画面 ${Math.round(step.ratio * 100)}%`, `Uploading frames ${Math.round(step.ratio * 100)}%`)
                  : state?.spin ? t('重新拍摄上传', 'Replace with a new video') : t('选择视频', 'Choose a video')}
              <input type="file" accept="video/*" hidden disabled={busy} onChange={choose} />
            </label>
            {step?.kind === 'extract' && <button type="button" className="btn ghost" onClick={() => abort.current?.abort()}>{t('取消', 'Cancel')}</button>}
          </div>
          {step && <div className="progress"><span style={{ width: `${step.ratio * 100}%` }} /></div>}
          {step?.kind === 'extract' && <p className="hint">{t('读取时请不要锁屏或切到别的应用。', 'Keep the screen on and stay in this app while it reads.')}</p>}
        </section>

        {error && <div className="flag bad">{error}</div>}

        {state && (
          <section className="card pad">
            <h2>
              {t('效果预览', 'Preview')}{' '}
              {state.building && <span className="tag">{t('正在处理（约一两分钟）…', 'Processing (a minute or two)…')}</span>}
            </h2>
            {state.error && <div className="flag bad">{t('处理失败：', 'Processing failed: ')}{state.error}</div>}
            {state.warnings.map((w) => <div key={w} className="flag warn">{w}</div>)}
            {state.spin
              ? <SpinViewer key={state.spin.version} carId={carId} spin={state.spin} />
              : <p className="hint">{t('还没有。上传后处理完会显示在这里，租户在车辆页看到的就是这个效果。', 'Nothing yet. Once processed it appears here, exactly as renters will see it.')}</p>}
            {state.spin && !state.building && <button type="button" className="chip" onClick={remove}>{t('删除', 'Delete')}</button>}
          </section>
        )}
      </main>
    </div>
  )
}
