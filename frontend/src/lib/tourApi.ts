import { useEffect, useState } from 'react'
import type { Panorama } from '../types'

// 车内漫游：由 media-service 根据车主上传的全景视频自动生成。

export type TourUpload = {
  id: string
  filename: string
  seq: number // 第几次上传，1 以后都是补拍
  createdAt: number
  status: 'uploading' | 'queued' | 'processing' | 'done' | 'failed'
  stage: '' | 'stitching' | 'analyzing'
  done: number
  total: number
  error: string
  zones?: string[]
  size?: number
}

export type TourNode = {
  id: string
  label: string
  src: string
  links: { to: string; yaw: number; label: string }[]
  uploadId: string
  time: number
  personOrHand: 'none' | 'small' | 'large'
  lowLight: boolean // 原片曝光明显不足或过曝，已自动修，但建议补拍
}

export type TourState = {
  version: number
  nodes: TourNode[]
  missing: string[] // 还没有的位置，例如「第三排」
  building: boolean
  error: string
  uploads: TourUpload[]
  busy: boolean
}

export const ZONE_LABEL: Record<string, string> = { boot: '后备箱', third_row: '第三排', second_row: '第二排', front_seats: '前排' }

export async function fetchTour(carId: string): Promise<TourState> {
  const res = await fetch(`/api/tour/${carId}`)
  if (!res.ok) throw new Error(`读取车内漫游失败（${res.status}）`)
  return res.json()
}

export async function deleteUpload(carId: string, uploadId: string): Promise<void> {
  const res = await fetch(`/api/tour/${carId}/uploads/${uploadId}`, { method: 'DELETE' })
  if (!res.ok) throw new Error((await res.json().catch(() => null))?.detail ?? `删除失败（${res.status}）`)
}

// 用 XMLHttpRequest 上传，才能拿到上传进度（视频可能有几个 GB）。
export function uploadTourVideo(carId: string, file: File, onProgress: (ratio: number) => void): Promise<TourUpload> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest()
    xhr.open('POST', `/api/tour/${carId}/uploads`)
    xhr.upload.onprogress = (e) => e.lengthComputable && onProgress(e.loaded / e.total)
    xhr.onload = () => {
      const body = (() => { try { return JSON.parse(xhr.responseText) } catch { return null } })()
      if (xhr.status >= 200 && xhr.status < 300) resolve(body)
      else reject(new Error(body?.detail ?? `上传失败（${xhr.status}）`))
    }
    xhr.onerror = () => reject(new Error('网络中断，上传失败'))
    const form = new FormData()
    form.append('file', file)
    xhr.send(form)
  })
}

// 读取漫游；有任务在跑时每 3 秒刷新一次。
export function useTour(carId: string) {
  const [state, setState] = useState<TourState | null>(null)
  const [error, setError] = useState('')
  const [tick, setTick] = useState(0)

  useEffect(() => {
    let cancelled = false
    fetchTour(carId)
      .then((s) => { if (!cancelled) { setState(s); setError('') } })
      .catch((e: unknown) => { if (!cancelled) setError(e instanceof Error ? e.message : String(e)) })
    return () => { cancelled = true }
  }, [carId, tick])

  const active = state ? state.busy || state.building : false
  useEffect(() => {
    if (!active) return
    const id = window.setTimeout(() => setTick((t) => t + 1), 3000)
    return () => window.clearTimeout(id)
  }, [active, state])

  return { state, error, refresh: () => setTick((t) => t + 1) }
}

export function tourPanoramas(state: TourState): Panorama[] {
  return state.nodes.map((n, i) => ({
    id: `tour-${n.id}`,
    label: i === 0 ? '车内漫游' : n.label,
    kind: 'image',
    src: n.src,
    spots: [],
    place: n.label,
    links: n.links.map((l) => ({ to: `tour-${l.to}`, yaw: l.yaw, label: l.label })),
    ...(i === 0 ? {} : { hiddenTab: true as const }),
  }))
}
