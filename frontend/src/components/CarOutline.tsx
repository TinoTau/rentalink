import { mpvOutlines, type Outline } from '../lib/carOutlines'

// 引导拍照的取景虚线：每个角度一个车辆轮廓（车身、车窗、车轮），对准了再拍。
// 左、右按站在车尾、面朝车头时的左右。图里车头朝哪边，就是站在那个位置看到的样子。
//
// MPV 用一台真实 Alphard 八个角度描出来的轮廓（lib/carOutlines.ts）；别的车型暂时用通用的示意轮廓。
// 坐标统一在 400×300（4:3）里；相机取景时 viewBox 按实际画面比例展开，和视频一样「铺满裁切」，虚线就落在画面里该在的位置。

const side = 'M6 44 Q5 34 14 32 L30 30 L42 18 Q46 15 54 15 L72 15 Q80 15 86 22 L92 30 Q96 32 96 38 L96 44 Z'
const sideWindows = 'M33 30 L44 19 L56 19 L56 30 Z M60 19 L72 19 Q78 19 83 25 L87 30 L60 30 Z'
const front = 'M14 46 L14 30 Q14 26 20 24 L28 12 Q30 9 36 9 L64 9 Q70 9 72 12 L80 24 Q86 26 86 30 L86 46 Z'
const frontGlass = 'M27 24 L34 13 L66 13 L73 24 Z'
const quarter = 'M6 46 L6 32 Q6 28 12 27 L22 14 Q25 11 31 11 L60 11 Q67 11 72 17 L80 27 Q94 29 94 36 L94 46 Z'
const quarterGlass = 'M17 27 L26 15 L44 15 L44 27 Z M48 15 L60 15 Q65 15 69 20 L74 27 L48 27 Z'

type Generic = { body: string; glass: string; wheels: [number, number][]; mirror?: boolean }

// 通用示意轮廓（100×56），放进 400×300 时缩放居中
const generic: Record<string, Generic> = {
  front: { body: front, glass: frontGlass, wheels: [[22, 47], [78, 47]] },
  rear: { body: front, glass: 'M28 24 L35 14 L65 14 L72 24 Z', wheels: [[22, 47], [78, 47]] },
  left: { body: side, glass: sideWindows, wheels: [[24, 45], [78, 45]] },
  right: { body: side, glass: sideWindows, wheels: [[24, 45], [78, 45]], mirror: true },
  front_left: { body: quarter, glass: quarterGlass, wheels: [[20, 47], [64, 47], [84, 46]], mirror: true },
  front_right: { body: quarter, glass: quarterGlass, wheels: [[20, 47], [64, 47], [84, 46]] },
  rear_left: { body: quarter, glass: quarterGlass, wheels: [[20, 47], [64, 47], [84, 46]], mirror: true },
  rear_right: { body: quarter, glass: quarterGlass, wheels: [[20, 47], [64, 47], [84, 46]] },
}

const byType: Record<string, Record<string, Outline>> = { MPV: mpvOutlines }

/** 有没有按真车描的轮廓（没有的话取景框里的虚线只是示意）。 */
export const hasRealOutline = (carType?: string) => !!carType && carType in byType

export function CarOutline({ angle, carType, className, aspect }: { angle: string; carType?: string; className?: string; aspect?: number }) {
  // aspect：相机画面的宽高比。给了就把 viewBox 从 400×300 向两边（或上下）展开到同样比例，配合 slice 和视频对齐。
  const a = aspect && aspect > 0 ? aspect : 4 / 3
  const [w, h] = a >= 4 / 3 ? [300 * a, 300] : [400, 400 / a]
  const viewBox = `${200 - w / 2} ${150 - h / 2} ${w} ${h}`
  const fit = aspect ? 'xMidYMid slice' : 'xMidYMid meet'

  if (angle === 'dashboard') {
    return (
      <svg viewBox={viewBox} preserveAspectRatio={fit} className={className} aria-hidden="true">
        <g transform="translate(20 45) scale(3.6)">
          <rect x="6" y="10" width="88" height="36" rx="12" vectorEffect="non-scaling-stroke" />
          <circle cx="32" cy="28" r="12" vectorEffect="non-scaling-stroke" />
          <circle cx="68" cy="28" r="12" vectorEffect="non-scaling-stroke" />
          <rect x="42" y="34" width="16" height="7" rx="2" vectorEffect="non-scaling-stroke" />
        </g>
      </svg>
    )
  }

  const real = carType ? byType[carType]?.[angle] : undefined
  if (real) {
    return (
      <svg viewBox={viewBox} preserveAspectRatio={fit} className={className} aria-hidden="true">
        <path d={real.body} vectorEffect="non-scaling-stroke" />
        {real.glass.map((g) => <path key={g} className="glass" d={g} vectorEffect="non-scaling-stroke" />)}
        {real.wheels.map(([cx, cy, rx, ry, rot]) => (
          <ellipse key={`${cx},${cy}`} className="wheel" cx={cx} cy={cy} rx={rx} ry={ry} transform={rot ? `rotate(${rot} ${cx} ${cy})` : undefined} vectorEffect="non-scaling-stroke" />
        ))}
      </svg>
    )
  }

  const s = generic[angle] ?? generic.left
  return (
    <svg viewBox={viewBox} preserveAspectRatio={fit} className={className} aria-hidden="true">
      <g transform="translate(20 45) scale(3.6)">
        <g transform={s.mirror ? 'translate(100 0) scale(-1 1)' : undefined}>
          <path d={s.body} vectorEffect="non-scaling-stroke" />
          <path className="glass" d={s.glass} vectorEffect="non-scaling-stroke" />
          {s.wheels.map(([x, y]) => <circle key={x} className="wheel" cx={x} cy={y} r="7" vectorEffect="non-scaling-stroke" />)}
        </g>
      </g>
    </svg>
  )
}
