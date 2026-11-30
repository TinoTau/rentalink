import { useEffect, useRef, useState } from 'react'
import * as THREE from 'three'
import { useLang } from '../i18n'
import type { TourNode } from '../types'

// 车内漫游：在车里连续走动，不是在几个点之间跳。
// 每个机位是一张按车身转正的全景 + 深度图 + 在车里的位置。全景按自己的深度贴在一个变形的球面上，只画最近的那个机位，
// 换机位时交叉淡化。站在机位上时就是原始画面；离开机位时画面按深度产生视差，但只按实际距离的 PARALLAX 倍去算——
// 深度图在前后物体交界处不准，视差算足了交界会被拉出拖影，减小后拖影不明显，走动的感觉还在。
// 操作：拖动环视；电脑上滚轮前后走，手机上双指张开往前、捏合往后；点小地图走过去；键盘 W A S D / 方向键。
// 能走的范围是各机位围成的那一片（凸包）外扩一点。

const DW = 512
const DH = 256 // 深度图尺寸
const PARALLAX = 0.28 // 离开机位时，视差按实际距离的这么多倍算
const MARGIN = 0.1 // 能走出机位围成的范围多远（和深度同一单位）
const SLOTS = 2 // 同时画几个机位（换机位时的淡化要两个）
const FADE = 450 // 换机位时交叉淡化多少毫秒
const HYSTERESIS = 0.05 // 另一个机位要近出这么多才换（和深度同一单位）
const FLAT_DEPTH = 2.5 // 没有深度图的旧数据按这个距离贴

type Node = {
  id: string
  label: string
  p: THREE.Vector3
  img: HTMLImageElement
  material: THREE.ShaderMaterial
  geometry: THREE.BufferGeometry
  scene: THREE.Scene
  tex: THREE.Texture | null
  used: number
}

const meshVS = `
  varying vec2 vUv;
  void main(){ vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }`
const meshFS = `
  uniform sampler2D map; varying vec2 vUv;
  void main(){ gl_FragColor = vec4(texture2D(map, vUv).rgb, 1.0); }`
const blendFS = `
  uniform sampler2D t0, t1, t2; uniform vec3 w; varying vec2 vUv;
  void main(){
    vec4 a = texture2D(t0, vUv), b = texture2D(t1, vUv), c = texture2D(t2, vUv);
    gl_FragColor = vec4((a.rgb * w.x + b.rgb * w.y + c.rgb * w.z) / max(w.x + w.y + w.z, 1e-5), 1.0);
  }`

// 车的坐标（x 右、y 下、z 前）→ three.js（x 右、y 上、-z 前）
const toThree = (p: number[]) => new THREE.Vector3(p[0] ?? 0, -(p[1] ?? 0), -(p[2] ?? 0))

/** 走到某个机位、转到某个方向（度，车头 0、右为正）。n 每次加一，同一个机位也会重新走过去。 */
export type WalkFocus = { id: string; yaw: number | null; n: number }

export function WalkViewer({ nodes, focus }: { nodes: TourNode[]; focus?: WalkFocus }) {
  const focusRef = useRef<WalkFocus | undefined>(focus)
  focusRef.current = focus
  const { t } = useLang()
  const stage = useRef<HTMLDivElement>(null)
  const canvas = useRef<HTMLCanvasElement>(null)
  const map = useRef<SVGSVGElement>(null)
  const [progress, setProgress] = useState(0)
  const [ready, setReady] = useState(false)
  const [error, setError] = useState('')
  const [here, setHere] = useState(nodes[0]?.label ?? '')
  const [hint, setHint] = useState(true)

  useEffect(() => {
    const el = canvas.current!
    const svg = map.current!
    let disposed = false
    let frameId = 0
    const cleanups: (() => void)[] = []
    let renderer: THREE.WebGLRenderer
    try {
      renderer = new THREE.WebGLRenderer({ canvas: el, antialias: false })
    } catch {
      setError(t('这台设备不支持 3D 显示（WebGL），无法查看车内漫游。', 'This device can\'t show 3D (WebGL), so the walk-through isn\'t available.'))
      return
    }
    renderer.setPixelRatio(Math.min(devicePixelRatio, 2))
    const maxAniso = renderer.capabilities.getMaxAnisotropy()

    const load = async (n: TourNode, i: number): Promise<Node> => {
      const [depth, img] = await Promise.all([
        n.depth ? fetch(n.depth).then((r) => r.blob()).then(readDepth) : Promise.resolve(null),
        loadImage(n.src),
      ])
      const p = toThree(n.position)
      const material = new THREE.ShaderMaterial({ vertexShader: meshVS, fragmentShader: meshFS, side: THREE.DoubleSide, uniforms: { map: { value: null } } })
      const geometry = sphereFor(depth ?? new Float32Array(DW * DH).fill(FLAT_DEPTH), p)
      const mesh = new THREE.Mesh(geometry, material)
      mesh.frustumCulled = false
      const scene = new THREE.Scene()
      scene.add(mesh)
      setProgress((x) => x + 1)
      return { id: n.id, label: n.label, p, img, material, geometry, scene, tex: null, used: i === 0 ? 1 : 0 }
    }

    Promise.all(nodes.map(load)).then((list) => {
      if (disposed) {
        list.forEach((n) => { n.geometry.dispose(); n.material.dispose() })
        return
      }
      start(list)
      setReady(true)
    }).catch((e: unknown) => setError(t(`车内漫游加载失败：${e instanceof Error ? e.message : e}`, `Couldn't load the walk-through: ${e instanceof Error ? e.message : e}`)))

    function start(list: Node[]) {
      // 贴图只给正在用的几个机位建（手机显存有限），久不用的释放
      const texture = (n: Node) => {
        if (!n.tex) {
          n.tex = new THREE.Texture(n.img)
          n.tex.colorSpace = THREE.NoColorSpace
          n.tex.anisotropy = maxAniso
          n.tex.wrapS = THREE.RepeatWrapping
          n.tex.needsUpdate = true
          n.material.uniforms.map.value = n.tex
        }
        n.used = performance.now()
      }
      const trim = (active: Node[]) => {
        const idle = list.filter((n) => n.tex && !active.includes(n)).sort((a, b) => a.used - b.used)
        while (idle.length && list.filter((n) => n.tex).length > SLOTS + 1) {
          const n = idle.shift()!
          n.tex!.dispose()
          n.tex = null
        }
      }

      const targets = Array.from({ length: SLOTS }, () => new THREE.WebGLRenderTarget(1, 1, { depthBuffer: true }))
      const blend = new THREE.ShaderMaterial({
        uniforms: { t0: { value: null }, t1: { value: null }, t2: { value: null }, w: { value: new THREE.Vector3() } },
        vertexShader: 'varying vec2 vUv; void main(){ vUv = uv; gl_Position = vec4(position.xy, 0.0, 1.0); }',
        fragmentShader: blendFS,
        depthTest: false,
        depthWrite: false,
      })
      const quad = new THREE.Mesh(new THREE.PlaneGeometry(2, 2), blend)
      quad.frustumCulled = false
      const quadScene = new THREE.Scene()
      quadScene.add(quad)
      const quadCam = new THREE.Camera()

      const camera = new THREE.PerspectiveCamera(75, 1, 0.02, 50)
      camera.rotation.order = 'YXZ'
      let yaw = 0
      let pitch = 0
      const pos = list[0].p.clone()
      const target = pos.clone()
      let dirty = true

      // ---- 能走的范围：机位在地面上的凸包外扩 MARGIN ----
      const hull = convexHull(list.map((n) => [n.p.x, n.p.z] as [number, number]))
      const clamp = (v: THREE.Vector3) => {
        if (hull.length >= 3) {
          const { inside, best, d } = nearestOnHull(hull, v.x, v.z)
          if (!inside && d > MARGIN) {
            v.x = best[0] + (v.x - best[0]) * MARGIN / d
            v.z = best[1] + (v.z - best[1]) * MARGIN / d
          }
        } else if (hull.length === 2) {
          const [a, b] = hull
          const ex = b[0] - a[0], ez = b[1] - a[1]
          const k = Math.max(0, Math.min(1, ((v.x - a[0]) * ex + (v.z - a[1]) * ez) / (ex * ex + ez * ez)))
          const qx = a[0] + k * ex, qz = a[1] + k * ez, d = Math.hypot(v.x - qx, v.z - qz)
          if (d > MARGIN) { v.x = qx + (v.x - qx) * MARGIN / d; v.z = qz + (v.z - qz) * MARGIN / d }
        } else {
          v.x = list[0].p.x
          v.z = list[0].p.z
        }
        let sw = 0, sy = 0 // 高度按附近机位插值
        for (const n of list) {
          const w = 1 / (Math.hypot(v.x - n.p.x, v.z - n.p.z) ** 2 + 1e-4)
          sw += w
          sy += w * n.p.y
        }
        v.y = sy / sw
        return v
      }
      const forward = () => new THREE.Vector3(-Math.sin(yaw), 0, -Math.cos(yaw))
      const walk = (dist: number) => {
        target.addScaledVector(forward(), dist)
        clamp(target)
        setHint(false)
      }

      // ---- 操作 ----
      const pointers = new Map<number, { x: number; y: number }>()
      let pinch = 0
      const on = <K extends keyof HTMLElementEventMap>(target: HTMLElement | Window, type: K, fn: (e: HTMLElementEventMap[K]) => void, opts?: AddEventListenerOptions) => {
        target.addEventListener(type, fn as EventListener, opts)
        cleanups.push(() => target.removeEventListener(type, fn as EventListener, opts))
      }
      on(el, 'pointerdown', (e) => {
        try { el.setPointerCapture(e.pointerId) } catch { /* 模拟事件没有真实指针 */ }
        pointers.set(e.pointerId, { x: e.clientX, y: e.clientY })
        el.classList.add('dragging')
        if (pointers.size === 2) {
          const [a, b] = [...pointers.values()]
          pinch = Math.hypot(a.x - b.x, a.y - b.y)
        }
      })
      on(el, 'pointermove', (e) => {
        const prev = pointers.get(e.pointerId)
        if (!prev) return
        const cur = { x: e.clientX, y: e.clientY }
        pointers.set(e.pointerId, cur)
        if (pointers.size === 1) {
          const k = camera.fov * Math.PI / 180 / el.clientHeight
          yaw += (cur.x - prev.x) * k
          pitch = Math.max(-1.45, Math.min(1.45, pitch + (cur.y - prev.y) * k))
          dirty = true
        } else if (pointers.size === 2) {
          const [a, b] = [...pointers.values()]
          const d = Math.hypot(a.x - b.x, a.y - b.y)
          if (pinch > 0) walk(Math.log(d / pinch) * 1.6) // 张开 = 往前，捏合 = 往后
          pinch = d
        }
      })
      const up = (e: PointerEvent) => {
        pointers.delete(e.pointerId)
        if (pointers.size < 2) pinch = 0
        if (!pointers.size) el.classList.remove('dragging')
      }
      on(el, 'pointerup', up)
      on(el, 'pointercancel', up)
      on(el, 'wheel', (e) => {
        e.preventDefault()
        walk(-(e.deltaMode === 1 ? e.deltaY * 16 : e.deltaY) * 0.0025) // 滚轮往前推 = 往前走
      }, { passive: false })
      const keys = new Set<string>()
      on(window, 'keydown', (e) => {
        const k = e.key.toLowerCase()
        if (['w', 's', 'a', 'd', 'arrowup', 'arrowdown', 'arrowleft', 'arrowright'].includes(k) && stage.current?.contains(document.activeElement)) {
          keys.add(k)
          e.preventDefault()
        }
      })
      on(window, 'keyup', (e) => keys.delete(e.key.toLowerCase()))
      on(window, 'blur', () => keys.clear())

      // ---- 小地图：车头朝上 ----
      const xs = hull.map((h) => h[0]), zs = hull.map((h) => h[1])
      const pad = MARGIN + 0.4
      const bx0 = Math.min(...xs) - pad, bx1 = Math.max(...xs) + pad, bz0 = Math.min(...zs) - pad, bz1 = Math.max(...zs) + pad
      const S = 100 / Math.max(bx1 - bx0, 0.5)
      const H = (bz1 - bz0) * S
      svg.setAttribute('viewBox', `0 0 100 ${H.toFixed(1)}`)
      const mx = (x: number) => (x - bx0) * S, mz = (z: number) => (z - bz0) * S
      const ring: [number, number][] = []
      for (let a = 0; a < 360; a += 10) {
        const r = a * Math.PI / 180
        let best = hull[0], bv = -Infinity
        for (const h of hull) { const v = h[0] * Math.cos(r) + h[1] * Math.sin(r); if (v > bv) { bv = v; best = h } }
        ring.push([best[0] + (MARGIN + 0.15) * Math.cos(r), best[1] + (MARGIN + 0.15) * Math.sin(r)])
      }
      svg.innerHTML = `<path class="floor" d="M${ring.map((p) => `${mx(p[0]).toFixed(1)} ${mz(p[1]).toFixed(1)}`).join(' L')} Z"/>` +
        list.map((n) => `<circle class="shot" cx="${mx(n.p.x).toFixed(1)}" cy="${mz(n.p.z).toFixed(1)}" r="2.4"/>`).join('') +
        '<path class="cone"/><circle class="me" r="5"/>'
      const coneEl = svg.querySelector('.cone')!, meEl = svg.querySelector('.me')!
      const drawMap = () => {
        const x = mx(pos.x), z = mz(pos.z)
        meEl.setAttribute('cx', x.toFixed(1))
        meEl.setAttribute('cy', z.toFixed(1))
        const half = camera.fov * camera.aspect * Math.PI / 360, r = 20
        const a1 = -yaw - half, a2 = -yaw + half
        coneEl.setAttribute('d', `M${x} ${z} L${x + r * Math.sin(a1)} ${z - r * Math.cos(a1)} A${r} ${r} 0 0 1 ${x + r * Math.sin(a2)} ${z - r * Math.cos(a2)} Z`)
      }
      const onMap = (e: MouseEvent) => {
        const b = svg.getBoundingClientRect()
        target.set((e.clientX - b.left) / b.width * 100 / S + bx0, 0, (e.clientY - b.top) / b.height * H / S + bz0)
        clamp(target)
        setHint(false)
      }
      svg.addEventListener('click', onMap)
      cleanups.push(() => svg.removeEventListener('click', onMap))

      // ---- 渲染 ----
      const resize = () => {
        const w = el.clientWidth, h = el.clientHeight
        if (!w || !h) return
        renderer.setSize(w, h, false)
        camera.aspect = w / h
        const hfov = 80 * Math.PI / 180 // 横向至少看到 80°：竖屏手机不会只看到一条缝
        camera.fov = Math.min(105, Math.max(65, 2 * Math.atan(Math.tan(hfov / 2) / camera.aspect) * 180 / Math.PI))
        camera.updateProjectionMatrix()
        const pr = renderer.getPixelRatio()
        targets.forEach((rt) => rt.setSize(Math.round(w * pr), Math.round(h * pr)))
        dirty = true
      }
      const observer = new ResizeObserver(resize)
      observer.observe(el)
      cleanups.push(() => observer.disconnect())
      resize()

      let handledFocus = focusRef.current ? -1 : 0
      let last = performance.now()
      let current = list[0]
      let previous: Node | null = null
      let fadeStart = 0
      const frame = (now: number) => {
        const dt = Math.min(0.05, (now - last) / 1000)
        last = now
        if (keys.size) {
          const f = forward(), side = new THREE.Vector3(-f.z, 0, f.x), v = new THREE.Vector3()
          if (keys.has('w') || keys.has('arrowup')) v.add(f)
          if (keys.has('s') || keys.has('arrowdown')) v.sub(f)
          if (keys.has('a')) v.sub(side)
          if (keys.has('d')) v.add(side)
          if (keys.has('arrowleft')) yaw += 1.6 * dt
          if (keys.has('arrowright')) yaw -= 1.6 * dt
          if (v.lengthSq()) { target.addScaledVector(v.normalize(), 1.2 * dt); clamp(target) }
          dirty = true
        }
        const f = focusRef.current
        if (f && f.n !== handledFocus) {
          handledFocus = f.n
          const n = list.find((x) => x.id === f.id)
          if (n) {
            target.copy(n.p)
            pos.copy(n.p)
            if (f.yaw != null) yaw = -f.yaw * Math.PI / 180 // 全景的方位角右为正，相机转角左为正
            pitch = 0
            setHint(false)
            dirty = true
          }
        }
        if (pos.distanceToSquared(target) > 1e-7) {
          pos.lerp(target, 1 - Math.pow(0.001, dt))
          dirty = true
        }
        if (dirty) {
          dirty = false
          camera.position.copy(pos)
          camera.rotation.set(pitch, yaw, 0)
          // 只画最近的那个机位（按它的深度变形，有视差、没有重影）。换到另一个机位时用 FADE 毫秒交叉淡化；
          // 另一个机位要近出 HYSTERESIS 才换，站在两个机位中间不会来回闪。
          const near = list.reduce((a, b) => (pos.distanceTo(b.p) < pos.distanceTo(a.p) ? b : a))
          if (near !== current && pos.distanceTo(near.p) < pos.distanceTo(current.p) - HYSTERESIS) {
            previous = current
            current = near
            fadeStart = now
            setHere(current.label)
          }
          const k = previous ? Math.min(1, (now - fadeStart) / FADE) : 1
          if (k >= 1) previous = null
          else dirty = true
          const ranked = previous ? [{ n: current }, { n: previous }] : [{ n: current }]
          const e = k * k * (3 - 2 * k)
          const w = previous ? [e, 1 - e] : [1]
          ranked.forEach((r, i) => {
            texture(r.n)
            camera.position.copy(r.n.p).lerp(pos, PARALLAX)
            camera.updateMatrixWorld()
            renderer.setRenderTarget(targets[i])
            renderer.setClearColor(0x000000, 1)
            renderer.clear()
            renderer.render(r.n.scene, camera)
          })
          trim(ranked.map((r) => r.n))
          renderer.setRenderTarget(null)
          blend.uniforms.t0.value = targets[0].texture
          blend.uniforms.t1.value = targets[Math.min(1, ranked.length - 1)].texture
          blend.uniforms.t2.value = targets[Math.min(2, ranked.length - 1)].texture
          blend.uniforms.w.value.set(w[0], w[1] ?? 0, 0)
          renderer.render(quadScene, quadCam)
          drawMap()
        }
        frameId = requestAnimationFrame(frame)
      }
      frameId = requestAnimationFrame(frame)

      if (import.meta.env.DEV) {
        // 开发时调试用：window.__walk.go(x, z, yaw°) 直接站到车里某处（车的坐标：x 右、z 前）
        ;(window as unknown as Record<string, unknown>).__walk = {
          go: (x: number, z: number, yawDeg: number) => { target.set(x, 0, -z); clamp(target); pos.copy(target); yaw = yawDeg * Math.PI / 180; dirty = true },
        }
      }
      cleanups.push(() => {
        targets.forEach((rt) => rt.dispose())
        blend.dispose()
        quad.geometry.dispose()
        list.forEach((n) => { n.tex?.dispose(); n.geometry.dispose(); n.material.dispose() })
      })
    }

    return () => {
      disposed = true
      cancelAnimationFrame(frameId)
      cleanups.forEach((c) => c())
      renderer.dispose()
    }
  // 机位变了（新版本）由外层换 key 重建；t 只随语言变，切换语言时整页重建
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])

  const fullscreen = () => {
    if (document.fullscreenElement) void document.exitFullscreen()
    else void stage.current?.requestFullscreen?.()
  }

  return (
    <div>
      <div className="walk" ref={stage} tabIndex={0} aria-label={t('车内漫游：拖动环视，滚轮或双指缩放前后走动', 'Walk-through: drag to look around, scroll or pinch to move')}>
        <canvas ref={canvas} />
        <div className={`walk-hint ${hint && ready ? '' : 'gone'}`}>{t('滚轮 / 双指缩放 = 前后走', 'Scroll / pinch = walk')}</div>
        <div className="walk-map" title={t('点一下走过去', 'Tap to walk there')}><svg ref={map} /></div>
        <button className="walk-fs" onClick={fullscreen} aria-label={t('全屏', 'Full screen')}>⛶</button>
        {!ready && !error && <div className="walk-loading">{t(`正在加载车内画面… ${progress}/${nodes.length}`, `Loading… ${progress}/${nodes.length}`)}</div>}
      </div>
      {error && <div className="flag bad">{error}</div>}
      <p className="hint pano-hint">
        {t(`现在在：${here}附近。`, `Near: ${here}. `)}
        {t('拖动环视；电脑上滚轮前后走，手机上双指张开往前、捏合往后；点左下角小地图直接走过去。', 'Drag to look around; scroll (or pinch on a phone) to walk where you are looking; tap the map to go straight there.')}
      </p>
    </div>
  )
}

function loadImage(src: string) {
  return new Promise<HTMLImageElement>((ok, bad) => {
    const im = new Image()
    im.onload = () => ok(im)
    im.onerror = () => bad(new Error(src))
    im.src = src
  })
}

/** 深度图是 PNG：毫米，红 = 高 8 位，绿 = 低 8 位（新数据 2048×1024，旧数据 512×256），取成 512×256 给网格用。 */
async function readDepth(blob: Blob) {
  const bmp = await createImageBitmap(blob, { colorSpaceConversion: 'none', premultiplyAlpha: 'none' })
  const cv = document.createElement('canvas')
  cv.width = bmp.width
  cv.height = bmp.height
  const ctx = cv.getContext('2d', { willReadFrequently: true })!
  ctx.imageSmoothingEnabled = false // 编码过的深度不能插值
  ctx.drawImage(bmp, 0, 0)
  const px = ctx.getImageData(0, 0, bmp.width, bmp.height).data
  const sx = bmp.width / DW, sy = bmp.height / DH
  const out = new Float32Array(DW * DH)
  for (let y = 0; y < DH; y++) {
    for (let x = 0; x < DW; x++) {
      // 每格取几个点的对数平均：交界处过渡平缓，拖影短一些
      let sum = 0, cnt = 0
      for (let oy = 0.25; oy < 1; oy += 0.5) {
        for (let ox = 0.25; ox < 1; ox += 0.5) {
          const i = 4 * (Math.floor((y + oy) * sy) * bmp.width + Math.floor((x + ox) * sx))
          sum += Math.log(Math.max(0.05, (px[i] * 256 + px[i + 1]) / 1000))
          cnt++
        }
      }
      out[y * DW + x] = sum / cnt
    }
  }
  // 再轻轻抹平两遍（对数深度，[1 2 1] / 4）：交界处变成平缓的过渡，走动时是轻微的弯曲，不是毛边和拖影
  const tmp = new Float32Array(DW * DH)
  for (let pass = 0; pass < 2; pass++) {
    for (let y = 0; y < DH; y++) {
      for (let x = 0; x < DW; x++) {
        tmp[y * DW + x] = (out[y * DW + (x + DW - 1) % DW] + 2 * out[y * DW + x] + out[y * DW + (x + 1) % DW]) / 4
      }
    }
    for (let y = 0; y < DH; y++) {
      for (let x = 0; x < DW; x++) {
        out[y * DW + x] = (tmp[Math.max(0, y - 1) * DW + x] + 2 * tmp[y * DW + x] + tmp[Math.min(DH - 1, y + 1) * DW + x]) / 4
      }
    }
  }
  return out.map(Math.exp)
}

/** 按深度变形的球面：顶点放在深度像素中心（两极各加一排，经度首尾多一列，贴图横向重复），位置 = 机位 + 深度 × 方向。 */
function sphereFor(depth: Float32Array, p: THREE.Vector3) {
  const cols = DW + 1, rows = DH + 2
  const n = cols * rows
  const pos = new Float32Array(n * 3), uv = new Float32Array(n * 2)
  for (let j = 0; j < rows; j++) {
    const v = j === 0 ? 0 : j === rows - 1 ? 1 : (j - 0.5) / DH
    const th = (2 * v - 1) * Math.PI / 2
    const py = Math.min(DH - 1, Math.max(0, j - 1))
    for (let i = 0; i < cols; i++) {
      const u = (i + 0.5) / DW, ph = (2 * u - 1) * Math.PI, k = j * cols + i
      const r = depth[py * DW + (i % DW)]
      pos[3 * k] = p.x + r * Math.cos(th) * Math.sin(ph)
      pos[3 * k + 1] = p.y - r * Math.sin(th)
      pos[3 * k + 2] = p.z - r * Math.cos(th) * Math.cos(ph)
      uv[2 * k] = u
      uv[2 * k + 1] = 1 - v
    }
  }
  const idx = new Uint32Array((cols - 1) * (rows - 1) * 6)
  let m = 0
  for (let j = 0; j < rows - 1; j++) {
    for (let i = 0; i < cols - 1; i++) {
      const a = j * cols + i, b = a + 1, c = a + cols, d = c + 1
      idx[m++] = a; idx[m++] = c; idx[m++] = b; idx[m++] = b; idx[m++] = c; idx[m++] = d
    }
  }
  const g = new THREE.BufferGeometry()
  g.setAttribute('position', new THREE.BufferAttribute(pos, 3))
  g.setAttribute('uv', new THREE.BufferAttribute(uv, 2))
  g.setIndex(new THREE.BufferAttribute(idx, 1))
  return g
}

function convexHull(points: [number, number][]) {
  const pts = points.slice().sort((a, b) => a[0] - b[0] || a[1] - b[1])
  if (pts.length < 3) return pts
  const cross = (o: number[], a: number[], b: number[]) => (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
  const lower: [number, number][] = [], upper: [number, number][] = []
  for (const p of pts) { while (lower.length >= 2 && cross(lower[lower.length - 2], lower[lower.length - 1], p) <= 0) lower.pop(); lower.push(p) }
  for (const p of pts.slice().reverse()) { while (upper.length >= 2 && cross(upper[upper.length - 2], upper[upper.length - 1], p) <= 0) upper.pop(); upper.push(p) }
  return lower.slice(0, -1).concat(upper.slice(0, -1))
}

function nearestOnHull(hull: [number, number][], x: number, z: number) {
  let inside = true, best: [number, number] = hull[0], bd = Infinity
  for (let i = 0; i < hull.length; i++) {
    const a = hull[i], b = hull[(i + 1) % hull.length]
    const ex = b[0] - a[0], ez = b[1] - a[1]
    if (ex * (z - a[1]) - ez * (x - a[0]) < 0) inside = false
    const k = Math.max(0, Math.min(1, ((x - a[0]) * ex + (z - a[1]) * ez) / (ex * ex + ez * ez)))
    const qx = a[0] + k * ex, qz = a[1] + k * ez, d = Math.hypot(x - qx, z - qz)
    if (d < bd) { bd = d; best = [qx, qz] }
  }
  return { inside, best, d: bd }
}
