import { useEffect, useRef, useState } from 'react'
import type { Viewer } from '@photo-sphere-viewer/core'
import type { MarkersPlugin } from '@photo-sphere-viewer/markers-plugin'
import type { Panorama, PanoramaLink } from '../types'

// 车内全景：拖动转视角，滚轮 / 双指缩放。
// 有 links 的全景照片组成「漫游」：地上的箭头点一下就走到那个机位；
// 对着箭头方向放大到底会往前走，缩小到底会退回身后的机位。
// 切换标签时整个查看器重建（照片和视频的适配器不同）；漫游中走动只换图，不重建。

const DEFAULT_ZOOM = 30
const FORWARD_AT = 88 // 放大到这个程度，且正对着箭头，就往前走
const BACK_AT = 2 // 缩小到这个程度，且身后有箭头，就往后退
const FACING_DEG = 40 // 视线和箭头方向相差多少度以内算「正对着」

export function PanoramaViewer({ panoramas }: { panoramas: Panorama[] }) {
  const box = useRef<HTMLDivElement>(null)
  const tabs = panoramas.filter((p) => !p.hiddenTab)
  const [startId, setStartId] = useState(tabs[0].id)
  const [hereId, setHereId] = useState(tabs[0].id)
  const [error, setError] = useState('')
  const start = find(panoramas, startId)
  const here = find(panoramas, hereId)

  useEffect(() => {
    const el = box.current
    if (!el) return
    let viewer: Viewer | null = null
    let cancelled = false
    setError('')
    load(start)
      .then((create) => {
        if (cancelled) return
        viewer = create(el)
        if (start.kind === 'image') enableTour(viewer, panoramas, start, setHereId, setError)
      })
      .catch((e: unknown) => setError(`全景加载失败：${message(e)}`))
    return () => {
      cancelled = true
      viewer?.destroy()
    }
  }, [start, panoramas])

  const hint = here.kind === 'video'
    ? '视频播放时也可以拖动环视'
    : here.links?.length
      ? '点地上的箭头，或对着箭头放大，就能在车里走动；缩小到底退回去'
      : '拖动查看四周，点蓝色圆点看说明'

  return (
    <div>
      <div className="pano" ref={box} />
      {error && <div className="flag bad">{error}</div>}
      <div className="bar pano-tabs">
        {tabs.length > 1 && tabs.map((p) => (
          <button key={p.id} className={`chip ${p.id === startId ? 'on' : ''}`} onClick={() => { setStartId(p.id); setHereId(p.id) }}>
            {p.label}
          </button>
        ))}
      </div>
      <p className="hint pano-hint">{here.links?.length ? `现在在：${here.place ?? here.label}。` : ''}{hint}</p>
    </div>
  )
}

function find(all: Panorama[], id: string): Panorama {
  const p = all.find((x) => x.id === id)
  if (!p) throw new Error(`全景 ${id} 不存在`)
  return p
}

function message(e: unknown) {
  return e instanceof Error ? e.message : String(e)
}

// 两个方向之间的夹角（度，0–180）
function angleBetween(a: number, b: number) {
  const d = Math.abs(((a - b) % 360) + 360) % 360
  return d > 180 ? 360 - d : d
}

function enableTour(
  viewer: Viewer,
  all: Panorama[],
  first: Panorama,
  onMoved: (id: string) => void,
  onError: (msg: string) => void,
) {
  const markers = viewer.getPlugin<MarkersPlugin>('markers')
  let here = first
  let busy = false
  let lastZoom = DEFAULT_ZOOM

  const yawDeg = () => (viewer.getPosition().yaw * 180) / Math.PI

  const move = async (link: PanoramaLink, forward: boolean) => {
    if (busy) return
    busy = true
    try {
      const next = find(all, link.to)
      // 先把视线放平并朝移动方向推 / 拉镜头，再淡入下一个机位。所有机位都已对齐到同一个「前方」，朝向保持不变。
      await viewer.animate({ pitch: 0, zoom: forward ? 100 : 0, speed: 350 })
      markers.clearMarkers()
      await viewer.setPanorama(next.src, {
        transition: { speed: 450, rotation: false, effect: 'fade' },
        position: { yaw: viewer.getPosition().yaw, pitch: 0 }, // 走到新机位后视线回到水平
        zoom: DEFAULT_ZOOM,
        showLoader: false,
      })
      here = next
      markers.setMarkers(toMarkers(next))
      onMoved(next.id)
    } catch (e) {
      onError(`切换机位失败：${message(e)}`)
    } finally {
      lastZoom = viewer.getZoomLevel()
      busy = false
    }
  }

  markers.addEventListener('select-marker', ({ marker }) => {
    const link = here.links?.find((l) => `link-${l.to}` === marker.id)
    if (!link) return
    move(link, angleBetween(yawDeg(), link.yaw) < 90)
  })

  viewer.addEventListener('zoom-updated', ({ zoomLevel }) => {
    const zoomingIn = zoomLevel > lastZoom
    lastZoom = zoomLevel
    if (busy || !here.links) return
    if (zoomingIn && zoomLevel >= FORWARD_AT) {
      const ahead = here.links.find((l) => angleBetween(yawDeg(), l.yaw) < FACING_DEG)
      if (ahead) move(ahead, true)
    } else if (!zoomingIn && zoomLevel <= BACK_AT) {
      const behind = here.links.find((l) => angleBetween(yawDeg() + 180, l.yaw) < FACING_DEG + 20)
      if (behind) move(behind, false)
    }
  })
}

const lang = { zoom: '缩放', zoomOut: '缩小', zoomIn: '放大', fullscreen: '全屏', close: '关闭', videoPlay: '播放 / 暂停', videoVolume: '音量' }

// 加载需要的模块，返回一个在容器里创建查看器的函数。
async function load(p: Panorama): Promise<(el: HTMLElement) => Viewer> {
  const [core, markers] = await Promise.all([
    import('@photo-sphere-viewer/core'),
    import('@photo-sphere-viewer/markers-plugin'),
    import('@photo-sphere-viewer/core/index.css'),
    import('@photo-sphere-viewer/markers-plugin/index.css'),
  ])
  const common = {
    defaultZoomLvl: DEFAULT_ZOOM,
    defaultPitch: 0, // 视线保持水平
    mousewheelCtrlKey: false, // 鼠标在全景框里时，滚轮直接缩放 / 走动
    touchmoveTwoFingers: false,
    loadingTxt: '加载全景…',
    lang,
  }
  const markersPlugin = markers.MarkersPlugin.withConfig({ markers: toMarkers(p) })

  if (p.kind === 'image') {
    return (el) => new core.Viewer({
      ...common,
      container: el,
      panorama: p.src,
      navbar: ['zoom', 'fullscreen'],
      plugins: [markersPlugin],
    })
  }

  const [adapter, video] = await Promise.all([
    import('@photo-sphere-viewer/equirectangular-video-adapter'),
    import('@photo-sphere-viewer/video-plugin'),
    import('@photo-sphere-viewer/video-plugin/index.css'),
  ])
  return (el) => {
    // 自己建 <video>：iPhone 必须 muted + playsInline 才能自动播放；循环播放方便环视。
    const v = document.createElement('video')
    v.src = p.src
    v.loop = true
    v.muted = true
    v.playsInline = true
    v.crossOrigin = 'anonymous'
    return new core.Viewer({
      ...common,
      container: el,
      adapter: [adapter.EquirectangularVideoAdapter, { autoplay: true, muted: true }],
      panorama: { source: v },
      navbar: ['videoPlay', 'videoTime', 'zoom', 'fullscreen'],
      plugins: [markersPlugin, [video.VideoPlugin, { progressbar: true, bigbutton: true }]],
    })
  }
}

function toMarkers(p: Panorama) {
  const spots = p.spots.map((s, i) => ({
    id: `${p.id}-${i}`,
    position: { yaw: `${s.yaw}deg`, pitch: `${s.pitch}deg` },
    html: '<span class="pano-spot">i</span>',
    size: { width: 32, height: 32 },
    anchor: 'center center',
    tooltip: { content: s.text, trigger: 'click' as const },
  }))
  const links = (p.links ?? []).map((l) => ({
    id: `link-${l.to}`,
    position: { yaw: `${l.yaw}deg`, pitch: `${l.pitch ?? -28}deg` },
    html: `<span class="pano-link"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 4 L20 16 L12 12.5 L4 16 Z"/></svg></span>`,
    size: { width: 48, height: 48 },
    anchor: 'center center',
    tooltip: { content: l.label, trigger: 'hover' as const },
  }))
  return [...spots, ...links]
}
