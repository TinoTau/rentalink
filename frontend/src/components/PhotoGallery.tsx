import { useEffect, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from 'react'
import { useLang } from '../i18n'
import type { Car } from '../types'
import { CarPicture } from './CarPicture'

// 外观照片：按角度顺序绕车一圈。手指或鼠标左右拖动切换（拖过 1/5 宽度或甩一下就翻页，首尾相接），
// 两侧箭头、键盘左右键也可以；下面的角度标签直接跳到那个角度。
export function PhotoGallery({ car, empty }: { car: Pick<Car, 'name' | 'photos'>; empty?: ReactNode }) {
  const { t } = useLang()
  const [index, setIndex] = useState(0)
  const [dx, setDx] = useState(0)
  // 哪几张要加载：当前和左右相邻的，加上看过的。不用浏览器的 loading="lazy"：直接跳到远处的角度时，
  // 有的浏览器不会开始加载那张，显示成破图。
  const [wanted, setWanted] = useState<Set<number>>(() => new Set([0, 1]))
  const [failed, setFailed] = useState<Record<number, number>>({})
  const drag = useRef<{ id: number; x: number; y: number; t: number; horizontal: boolean | null } | null>(null)
  const frame = useRef<HTMLDivElement>(null)
  const count = car.photos.length

  useEffect(() => {
    if (count === 0) return
    setWanted((w) => {
      const near = [index, (index + 1) % count, (index - 1 + count) % count]
      return near.every((i) => w.has(i)) ? w : new Set([...w, ...near])
    })
  }, [index, count])

  if (count === 0) {
    return empty ?? <div className="card hero"><div className="pic"><CarPicture car={car as Car} /></div></div>
  }

  const go = (i: number) => setIndex(((i % count) + count) % count)

  const down = (e: PointerEvent<HTMLDivElement>) => {
    if (e.pointerType === 'mouse' && e.button !== 0) return
    drag.current = { id: e.pointerId, x: e.clientX, y: e.clientY, t: performance.now(), horizontal: null }
  }
  const move = (e: PointerEvent<HTMLDivElement>) => {
    const d = drag.current
    if (!d || d.id !== e.pointerId) return
    const mx = e.clientX - d.x
    const my = e.clientY - d.y
    if (d.horizontal === null && Math.hypot(mx, my) > 6) {
      d.horizontal = Math.abs(mx) > Math.abs(my) // 竖着拖是在滚页面，交给浏览器
      if (d.horizontal) e.currentTarget.setPointerCapture(e.pointerId)
    }
    if (d.horizontal) setDx(mx)
  }
  const up = (e: PointerEvent<HTMLDivElement>) => {
    const d = drag.current
    drag.current = null
    if (!d || d.id !== e.pointerId || !d.horizontal) { setDx(0); return }
    const mx = e.clientX - d.x
    const width = frame.current?.clientWidth ?? 1
    const fast = Math.abs(mx) / Math.max(1, performance.now() - d.t) > 0.5
    if (Math.abs(mx) > width / 5 || (fast && Math.abs(mx) > 20)) go(index + (mx < 0 ? 1 : -1))
    setDx(0)
  }
  const key = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.key === 'ArrowLeft') { e.preventDefault(); go(index - 1) }
    if (e.key === 'ArrowRight') { e.preventDefault(); go(index + 1) }
  }

  return (
    <div className="card gallery">
      <div
        ref={frame}
        className={`gallery-frame ${dx ? 'dragging' : ''}`}
        tabIndex={0}
        role="region"
        aria-roledescription="carousel"
        aria-label={t('外观照片，左右拖动切换', 'Exterior photos, drag left or right')}
        onPointerDown={down}
        onPointerMove={move}
        onPointerUp={up}
        onPointerCancel={up}
        onKeyDown={key}
      >
        <div className="gallery-track" style={{ transform: `translateX(calc(${-index * 100}% + ${dx}px))` }}>
          {car.photos.map((p, i) =>
            (failed[i] ?? 0) > 1 ? (
              <div key={p.src} className="gallery-missing">{t('这张照片没加载出来，请刷新页面。', 'This photo didn\'t load. Please refresh the page.')}</div>
            ) : (
              <img
                key={p.src}
                // 失败时带个参数重试一次（排除缓存或一时网络问题）
                src={wanted.has(i) ? (failed[i] ? `${p.src}?retry=1` : p.src) : undefined}
                alt={wanted.has(i) ? `${car.name} ${p.label}` : ''}
                draggable={false}
                onError={() => setFailed((f) => ({ ...f, [i]: (f[i] ?? 0) + 1 }))}
              />
            ))}
        </div>
        {count > 1 && (
          <>
            <button type="button" className="gallery-arrow prev" aria-label={t('上一张', 'Previous')} onClick={() => go(index - 1)}>‹</button>
            <button type="button" className="gallery-arrow next" aria-label={t('下一张', 'Next')} onClick={() => go(index + 1)}>›</button>
            <span className="gallery-count">{car.photos[index].label} · {index + 1}/{count}</span>
          </>
        )}
      </div>
      <div className="gallery-tabs">
        {car.photos.map((p, i) => (
          <button key={p.src} type="button" className={`chip ${i === index ? 'on' : ''}`} onClick={() => go(i)}>
            {p.label}
          </button>
        ))}
      </div>
    </div>
  )
}
