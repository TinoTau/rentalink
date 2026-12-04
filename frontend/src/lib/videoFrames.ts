// 车外 360：在浏览器里从车主选的视频按时间均匀抽帧，只上传这些画面（几 MB 到几十 MB），视频本身不上传。
// 几百 MB、几 GB 的视频也行：浏览器边读边解码，不会整个读进内存。

export class UnsupportedVideoError extends Error {}

/** 每秒抽几帧、最多最少几帧（服务器再从中挑出等角度的 72 张）。 */
const PER_SECOND = 3
const MIN_FRAMES = 48
const MAX_FRAMES = 240
const LONG_EDGE = 1280

function once(target: EventTarget, ok: string, ms: number): Promise<void> {
  return new Promise((resolve, reject) => {
    const timer = window.setTimeout(() => { cleanup(); reject(new UnsupportedVideoError('timeout')) }, ms)
    const done = () => { cleanup(); resolve() }
    const fail = () => { cleanup(); reject(new UnsupportedVideoError('error')) }
    const cleanup = () => {
      window.clearTimeout(timer)
      target.removeEventListener(ok, done)
      target.removeEventListener('error', fail)
    }
    target.addEventListener(ok, done)
    target.addEventListener('error', fail)
  })
}

/**
 * 抽帧：返回按时间顺序的 JPEG（长边不超过 1280）。onProgress(已抽, 总数)。
 * 浏览器解不开这个格式（比如部分 Windows 浏览器打不开 iPhone 的 HEVC）时抛 UnsupportedVideoError。
 */
export async function extractFrames(file: File, onProgress: (done: number, total: number) => void, signal?: AbortSignal): Promise<Blob[]> {
  const url = URL.createObjectURL(file)
  const video = document.createElement('video')
  video.muted = true
  video.playsInline = true
  video.preload = 'auto'
  video.src = url
  try {
    await once(video, 'loadeddata', 20000)
    if (!video.videoWidth || !Number.isFinite(video.duration) || video.duration <= 0) throw new UnsupportedVideoError('no video')
    // iOS Safari 要先播一下才肯按时间跳帧
    try { await video.play(); video.pause() } catch { /* 不能播也没关系 */ }

    const count = Math.max(MIN_FRAMES, Math.min(MAX_FRAMES, Math.round(video.duration * PER_SECOND)))
    const scale = Math.min(1, LONG_EDGE / Math.max(video.videoWidth, video.videoHeight))
    const canvas = document.createElement('canvas')
    canvas.width = Math.round(video.videoWidth * scale)
    canvas.height = Math.round(video.videoHeight * scale)
    const ctx = canvas.getContext('2d')!
    const frames: Blob[] = []
    for (let i = 0; i < count; i++) {
      if (signal?.aborted) throw new DOMException('aborted', 'AbortError')
      const seeked = once(video, 'seeked', 15000)
      video.currentTime = Math.min(video.duration - 0.05, ((i + 0.5) * video.duration) / count)
      await seeked
      ctx.drawImage(video, 0, 0, canvas.width, canvas.height)
      const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.82))
      if (!blob) throw new UnsupportedVideoError('encode')
      frames.push(blob)
      onProgress(i + 1, count)
    }
    return frames
  } finally {
    video.removeAttribute('src')
    video.load()
    URL.revokeObjectURL(url)
  }
}
