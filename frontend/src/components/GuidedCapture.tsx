import { useEffect, useRef, useState, type ChangeEvent } from 'react'
import { useLang } from '../i18n'
import type { Photo, PhotoAngle } from '../types'
import { CarOutline } from './CarOutline'

// 车外引导拍照：按角度依次拍，取景框里叠一层车辆轮廓虚线，对准了再拍。
// 拍完马上上传，AI 只检查拍得对不对（角度、整辆车在框内、清晰、亮度），不判断车况。
//
// 实时取景需要浏览器开放摄像头，手机上只有 https 网站才行；局域网 http 测试时自动改用系统相机
// （先看一眼示意轮廓，再打开相机拍）。
const liveCameraAvailable = typeof navigator !== 'undefined' && !!navigator.mediaDevices?.getUserMedia && window.isSecureContext

export function GuidedCapture({
  angles,
  photos,
  aiEnabled,
  carType,
  upload,
  confirmFuel,
}: {
  angles: PhotoAngle[]
  photos: Photo[]
  aiEnabled: boolean
  /** 车型（MPV 等），用来选对应的取景轮廓 */
  carType?: string
  upload: (angle: string, file: Blob) => Promise<Photo>
  /** 交接时双方确认油量（只在交接页给）。AI 读的油量是参考，点对的那一格改过来。 */
  confirmFuel?: (photo: Photo, eighths: number) => Promise<unknown>
}) {
  const { t } = useLang()
  const byAngle = new Map(photos.map((p) => [p.angle, p]))
  const firstOpen = angles.find((a) => byAngle.get(a.key)?.verdict !== 'pass' && byAngle.get(a.key)?.verdict !== 'unchecked')
  const [current, setCurrent] = useState(firstOpen?.key ?? angles[0]?.key)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [camera, setCamera] = useState(false)
  const fileInput = useRef<HTMLInputElement>(null)
  const angle = angles.find((a) => a.key === current) ?? angles[0]
  const photo = byAngle.get(angle.key)
  const done = angles.filter((a) => ['pass', 'unchecked'].includes(byAngle.get(a.key)?.verdict ?? '')).length

  const send = async (file: Blob) => {
    setBusy(true)
    setError('')
    try {
      const result = await upload(angle.key, file)
      if (result.verdict !== 'retake') {
        const next = angles.find((a) => a.key !== angle.key && !['pass', 'unchecked'].includes(byAngle.get(a.key)?.verdict ?? ''))
        if (next) setCurrent(next.key)
      }
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy(false)
    }
  }
  const onFile = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (file) void send(file)
  }

  return (
    <div className="capture">
      <div className="angle-grid">
        {angles.map((a) => {
          const v = byAngle.get(a.key)?.verdict
          return (
            <button key={a.key} className={`angle ${a.key === angle.key ? 'on' : ''} ${v ?? ''}`} onClick={() => setCurrent(a.key)}>
              <CarOutline angle={a.key} carType={carType} className="outline-sm" />
              <span>{a.label}</span>
              <small>{v === 'pass' ? t('✓ 通过', '✓ OK') : v === 'retake' ? t('需要重拍', 'Retake') : v === 'unchecked' ? t('已拍', 'Taken') : t('未拍', 'To do')}</small>
            </button>
          )
        })}
      </div>
      <p className="hint">{t('已完成', 'Done')} {done} / {angles.length}</p>

      <div className="card pad">
        <div className="sum"><h2>{angle.label}</h2>{photo && <span className={`tag ${photo.verdict === 'retake' ? 'bad' : 'ok'}`}>{photo.verdict === 'retake' ? t('需要重拍', 'Retake') : photo.verdict === 'pass' ? t('通过', 'OK') : t('已拍（未检查）', 'Taken (not checked)')}</span>}</div>
        <p className="hint">{angle.tip}</p>
        <div className="frame">
          {photo ? <img src={photo.src} alt={angle.label} /> : <CarOutline angle={angle.key} carType={carType} className="outline-lg" />}
        </div>
        {photo?.reason && <div className={`flag ${photo.verdict === 'retake' ? 'bad' : 'warn'}`}>{photo.reason}</div>}
        {Object.entries(photo?.readings ?? {}).some(([, v]) => v) && (
          <div className="flag ok">
            {t('AI 读数（请当面核对）', 'AI reading (check together)')}: {t('里程', 'odometer')} {photo!.readings.odometerKm ?? '—'} km · {t('油量', 'fuel')} {photo!.readings.fuel ?? '—'}{photo!.readings.rangeKm ? ` · ${t('续航', 'range')} ${photo!.readings.rangeKm} km` : ''} · {t('警告灯', 'warning lights')} {photo!.readings.warnings ?? '—'}
          </div>
        )}
        {confirmFuel && photo && angle.key === 'dashboard' && photo.verdict !== 'retake' && (
          <FuelPicker
            value={photo.readings.fuelEighths != null ? Number(photo.readings.fuelEighths) : undefined}
            confirmed={photo.readings.fuelConfirmed === 'true'}
            onPick={async (n) => {
              setError('')
              try {
                await confirmFuel(photo, n)
              } catch (err) {
                setError(err instanceof Error ? err.message : String(err))
              }
            }}
          />
        )}
        {error && <div className="flag bad">{error}</div>}
        <div className="bar">
          <button className={`btn ${busy ? 'disabled' : ''}`} disabled={busy} onClick={() => (liveCameraAvailable ? setCamera(true) : fileInput.current?.click())}>
            {busy ? (aiEnabled ? t('上传并检查中…', 'Uploading and checking…') : t('上传中…', 'Uploading…')) : photo ? t('重拍', 'Retake') : t('拍这张', 'Take photo')}
          </button>
          <label className="chip">
            {t('从相册选', 'From gallery')}
            <input type="file" accept="image/*" hidden onChange={onFile} disabled={busy} />
          </label>
          <input ref={fileInput} type="file" accept="image/*" capture="environment" hidden onChange={onFile} />
        </div>
        {!aiEnabled && <p className="hint">{t('没有配置 AI，照片不做检查，请自己确认拍清楚了。', 'AI isn\'t set up, so photos aren\'t checked. Make sure they\'re clear.')}</p>}
      </div>
      {camera && <CameraOverlay angle={angle} carType={carType} onClose={() => setCamera(false)} onShot={(blob) => { setCamera(false); void send(blob) }} />}
    </div>
  )
}

// 取景：请求 4:3 画面（和轮廓同比例）。轮廓的 viewBox 就是视频画面（不是 4:3 时以 4:3 为中心向一边展开），
// 再用 slice 铺满屏幕，和视频的 object-fit: cover 裁掉的是同一块，虚线就落在画面里对应的位置。
// 车外的角度要横着拍，手机竖着时提示转过来。
function CameraOverlay({ angle, carType, onClose, onShot }: { angle: PhotoAngle; carType?: string; onClose: () => void; onShot: (blob: Blob) => void }) {
  const { t } = useLang()
  const video = useRef<HTMLVideoElement>(null)
  const [error, setError] = useState('')
  const [aspect, setAspect] = useState(4 / 3)
  const [portrait, setPortrait] = useState(() => window.innerHeight > window.innerWidth)

  useEffect(() => {
    const onResize = () => setPortrait(window.innerHeight > window.innerWidth)
    window.addEventListener('resize', onResize)
    return () => window.removeEventListener('resize', onResize)
  }, [])

  useEffect(() => {
    let stream: MediaStream | null = null
    navigator.mediaDevices
      .getUserMedia({ video: { facingMode: { ideal: 'environment' }, width: { ideal: 2560 }, height: { ideal: 1920 }, aspectRatio: { ideal: 4 / 3 } }, audio: false })
      .then((s) => {
        stream = s
        if (video.current) video.current.srcObject = s
      })
      .catch((e: Error) => setError(t(`打不开摄像头：${e.message}。可以点「关闭」后用「从相册选」。`, `Can't open the camera: ${e.message}. Tap Close and use "From gallery" instead.`)))
    return () => stream?.getTracks().forEach((t) => t.stop())
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const shoot = () => {
    const v = video.current
    if (!v || !v.videoWidth) return
    const canvas = document.createElement('canvas')
    canvas.width = v.videoWidth
    canvas.height = v.videoHeight
    canvas.getContext('2d')!.drawImage(v, 0, 0)
    canvas.toBlob((blob) => blob && onShot(blob), 'image/jpeg', 0.9)
  }

  return (
    <div className="camera" role="dialog" aria-label={angle.label}>
      <video ref={video} autoPlay playsInline muted onLoadedMetadata={(e) => e.currentTarget.videoWidth && setAspect(e.currentTarget.videoWidth / e.currentTarget.videoHeight)} />
      <CarOutline angle={angle.key} carType={carType} aspect={aspect} className="outline-guide" />
      {portrait && angle.key !== 'dashboard' && (
        <div className="camera-rotate"><b>⟲</b>{t('请把手机横过来拍，整辆车才放得进取景框。', 'Turn the phone sideways so the whole car fits in the frame.')}</div>
      )}
      <div className="camera-top"><b>{angle.label}</b><span>{angle.tip}</span></div>
      {error && <div className="flag bad camera-error">{error}</div>}
      <div className="camera-bar">
        <button className="chip" onClick={onClose}>{t('关闭', 'Close')}</button>
        <button className="shutter" aria-label={t('拍照', 'Take photo')} onClick={shoot} />
        <span style={{ width: 64 }} />
      </div>
    </div>
  )
}


// 油量确认：E 到 F 九格（0–8），AI 读的那格先亮着；双方看着仪表盘照片点对的那一格。
function FuelPicker({ value, confirmed, onPick }: { value?: number; confirmed: boolean; onPick: (eighths: number) => void }) {
  const { t } = useLang()
  return (
    <div className="fuel-pick">
      <div className="sum">
        <b>{t('油量', 'Fuel')}</b>
        <span className={`tag ${confirmed ? 'ok' : 'warn'}`}>{confirmed ? t('已确认', 'Confirmed') : t('AI 读数，请双方确认', 'AI reading — please confirm together')}</span>
      </div>
      <div className="fuel-scale" role="radiogroup" aria-label={t('油量', 'Fuel')}>
        {Array.from({ length: 9 }, (_, n) => (
          <button key={n} type="button" role="radio" aria-checked={value === n} className={value === n ? 'on' : ''} onClick={() => onPick(n)}>
            {n === 0 ? 'E' : n === 8 ? 'F' : n === 4 ? '½' : ''}
          </button>
        ))}
      </div>
      <p className="hint">{t('对着照片里的油表指针点对应的那一格；点一下就算确认。', 'Tap the step that matches the needle in the photo — tapping confirms it.')}</p>
    </div>
  )
}
