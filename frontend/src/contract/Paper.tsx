import { useLayoutEffect, useRef, type ReactNode } from 'react'

/** A4 在 96dpi 下的像素：竖放 794 × 1123，横放反过来。 */
export const A4_SHORT = 794
export const A4_LONG = 1123

/**
 * 一页 A4 纸（#sheets 里的 .paper）。屏幕上按容器宽度等比缩小预览；打印和导出 PDF 时去掉缩放，按真实 A4 输出。
 * landscape：横放（登记簿）。
 */
export function Paper({ landscape = false, className = '', children }: { landscape?: boolean; className?: string; children: ReactNode }) {
  const wrap = useRef<HTMLDivElement>(null)
  const paper = useRef<HTMLDivElement>(null)
  const w = landscape ? A4_LONG : A4_SHORT
  const h = landscape ? A4_SHORT : A4_LONG

  useLayoutEffect(() => {
    const box = wrap.current
    const p = paper.current
    if (!box || !p) return
    const fit = () => {
      const scale = box.clientWidth / w
      box.style.height = `${h * scale}px`
      p.style.transform = `scale(${scale})`
    }
    fit()
    const ro = new ResizeObserver(fit)
    ro.observe(box)
    return () => ro.disconnect()
  }, [w, h])

  return (
    <div className={`paper-wrap ${landscape ? 'landscape' : ''}`} ref={wrap}>
      <div className={`paper ${landscape ? 'landscape' : ''} ${className}`} ref={paper}>{children}</div>
    </div>
  )
}
