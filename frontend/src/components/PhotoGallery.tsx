import { useState } from 'react'
import type { Car } from '../types'
import { CarPicture } from './CarPicture'

// 外观照片：左右滑动切换（手机上用 scroll-snap，桌面上点下面的缩略标签）。
export function PhotoGallery({ car }: { car: Car }) {
  const [index, setIndex] = useState(0)
  if (car.photos.length === 0) {
    return <div className="card hero"><div className="pic"><CarPicture car={car} /></div></div>
  }
  const go = (i: number, strip: HTMLElement | null) => {
    setIndex(i)
    strip?.children[i]?.scrollIntoView({ behavior: 'smooth', block: 'nearest', inline: 'start' })
  }
  return (
    <div className="card gallery">
      <div
        className="gallery-strip"
        onScroll={(e) => {
          const el = e.currentTarget
          setIndex(Math.round(el.scrollLeft / el.clientWidth))
        }}
      >
        {car.photos.map((p) => <img key={p.src} src={p.src} alt={`${car.name} ${p.label}`} draggable={false} />)}
      </div>
      <div className="gallery-tabs">
        {car.photos.map((p, i) => (
          <button
            key={p.src}
            className={`chip ${i === index ? 'on' : ''}`}
            onClick={(e) => go(i, e.currentTarget.parentElement?.previousElementSibling as HTMLElement | null)}
          >
            {p.label}
          </button>
        ))}
      </div>
    </div>
  )
}
