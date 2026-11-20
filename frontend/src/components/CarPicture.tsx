import type { Car } from '../types'

// 没有实拍照片前的车辆示意图。车主上传照片 / 360° 外观后替换。
export function CarPicture({ car }: { car: Car }) {
  const t = car.type === 'MPV' ? 14 : car.type === 'SUV' ? 8 : 0
  return (
    <svg viewBox="0 0 200 110" aria-hidden="true">
      <ellipse cx="100" cy="98" rx="80" ry="6" fill="rgb(0 0 0 / 12%)" />
      <path d={`M24 82 Q22 ${60 - t} 46 ${56 - t} L70 ${36 - t} Q78 ${30 - t} 92 ${30 - t} L134 ${30 - t} Q148 ${30 - t} 158 ${44 - t} L170 ${58 - t} Q180 ${60 - t} 180 74 L180 82 Z`} fill={car.color} />
      <path d={`M74 ${40 - t} L92 ${36 - t} L128 ${36 - t} Q140 ${36 - t} 148 ${48 - t} L152 ${56 - t} L66 ${56 - t} Z`} fill="#fff" opacity=".55" />
      <path d="M24 82 L180 82 L180 74 L24 76 Z" fill="rgb(0 0 0 / 18%)" />
      <circle cx="58" cy="84" r="13" fill="#262626" /><circle cx="58" cy="84" r="5" fill="#bfbfbf" />
      <circle cx="148" cy="84" r="13" fill="#262626" /><circle cx="148" cy="84" r="5" fill="#bfbfbf" />
    </svg>
  )
}
