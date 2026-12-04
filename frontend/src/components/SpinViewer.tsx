import { useEffect, useRef, useState, type PointerEvent as ReactPointerEvent } from 'react'
import type { SpinDto } from '../api/generated'
import { useLang } from '../i18n'

// 车外 360：一组等角度的画面，左右拖动（手机上用手指划）就像车在转台上转。
// 窄屏用小图（长边 640），宽屏用大图（1280）。先显示第一张，其余在后台加载，加载完自动转一圈提示可以拖。

/** 拖过多宽转一圈（相对于画面宽度）。 */
const TURN_PER_WIDTH = 1.1

export function SpinViewer({ carId, spin }: { carId: string; spin: SpinDto }) {
  const { t } = useLang()
  const box = useRef<HTMLDivElement>(null)
  const [index, setIndex] = useState(0)
  const [loaded, setLoaded] = useState(0)
  const [size] = useState<'small' | 'full'>(() => (window.innerWidth * (window.devicePixelRatio || 1) > 1100 ? 'full' : 'small'))
  const [touched, setTouched] = useState(false)
  const drag = useRef<{ x: number; start: number } | null>(null)
  const src = (i: number) => `/api/cars/${carId}/spin/${size}/${i}?v=${spin.version}`
  const n = spin.frames

  // 后台把所有画面加载进浏览器缓存，记下加载了多少张
  useEffect(() => {
    let cancelled = false
    let count = 0
    const images = Array.from({ length: n }, (_, i) => {
      const img = new Image()
      img.onload = img.onerror = () => { if (!cancelled) setLoaded(++count) }
      img.src = src(i)
      return img
    })
    return () => { cancelled = true; images.forEach((img) => { img.onload = img.onerror = null }) }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [carId, spin.version, size, n])

  // 全部加载完、用户还没动过：自动慢慢转一圈
  const ready = loaded >= n
  useEffect(() => {
    if (!ready || touched) return
    let i = 0
    const timer = window.setInterval(() => {
      i++
      setIndex(i % n)
      if (i >= n) window.clearInterval(timer)
    }, 2200 / n * 2)
    return () => window.clearInterval(timer)
  }, [ready, touched, n])

  const step = (delta: number) => { setTouched(true); setIndex((i) => (((i + delta) % n) + n) % n) }

  const down = (e: ReactPointerEvent) => {
    setTouched(true)
    drag.current = { x: e.clientX, start: index }
    e.currentTarget.setPointerCapture(e.pointerId)
  }
  const move = (e: ReactPointerEvent) => {
    if (!drag.current || !box.current) return
    const dx = e.clientX - drag.current.x
    const frames = Math.round((dx / (box.current.clientWidth * TURN_PER_WIDTH)) * n) * (spin.dragLeftNext ? -1 : 1)
    setIndex((((drag.current.start + frames) % n) + n) % n)
  }
  const up = () => { drag.current = null }

  return (
    <div className="spin">
      <div
        ref={box}
        className="spin-stage"
        style={{ aspectRatio: `${spin.width} / ${spin.height}` }}
        onPointerDown={down}
        onPointerMove={move}
        onPointerUp={up}
        onPointerCancel={up}
        role="slider"
        aria-label={t('车外 360°，左右拖动旋转', 'Exterior 360°, drag to turn')}
        aria-valuemin={0}
        aria-valuemax={n - 1}
        aria-valuenow={index}
        tabIndex={0}
        onKeyDown={(e) => {
          if (e.key === 'ArrowLeft') step(spin.dragLeftNext ? 1 : -1)
          if (e.key === 'ArrowRight') step(spin.dragLeftNext ? -1 : 1)
        }}
      >
        <img src={src(index)} alt="" draggable={false} />
        {!ready && <div className="spin-loading"><span style={{ width: `${(loaded / n) * 100}%` }} /></div>}
        {ready && !touched && <div className="spin-hint">⟷ {t('左右拖动看一圈', 'Drag to turn')}</div>}
      </div>
      <div className="spin-bar">
        <button type="button" className="chip" onClick={() => step(spin.dragLeftNext ? 1 : -1)} aria-label={t('向左转', 'Turn left')}>‹</button>
        <span className="muted">{Math.round((index / n) * 360)}°</span>
        <button type="button" className="chip" onClick={() => step(spin.dragLeftNext ? -1 : 1)} aria-label={t('向右转', 'Turn right')}>›</button>
      </div>
    </div>
  )
}
