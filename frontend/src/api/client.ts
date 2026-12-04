import { currentLang } from '../i18n'

/**
 * 接口地址带上当前语言（?culture=en）。只靠 Accept-Language 请求头时，手机浏览器可能把
 * 切换语言前的中文结果当缓存直接用；地址不同，中英文结果就不会混用。
 */
export function withLang(url: string): string {
  return url + (url.includes('?') ? '&' : '?') + 'culture=' + currentLang()
}

async function request<T>(url: string, init?: RequestInit): Promise<T> {
  const response = await fetch(withLang(url), {
    ...init,
    credentials: 'include',
    headers: {
      'Content-Type': 'application/json',
      'Accept-Language': currentLang(),
      ...(init?.headers ?? {}),
    },
  })

  if (!response.ok) {
    const text = await response.text()
    throw new Error(readProblem(text) || `${response.status} ${response.statusText}`)
  }

  if (response.status === 204) {
    return undefined as T
  }

  return response.json() as Promise<T>
}

function readProblem(text: string) {
  try {
    const parsed = JSON.parse(text) as { detail?: string; title?: string }
    return parsed.detail || parsed.title || text
  } catch {
    return text
  }
}

async function requestForm<T>(url: string, body: FormData, method = 'POST'): Promise<T> {
  const response = await fetch(withLang(url), { method, body, credentials: 'include', headers: { 'Accept-Language': currentLang() } })
  if (!response.ok) {
    const text = await response.text()
    throw new Error(readProblem(text) || `${response.status} ${response.statusText}`)
  }
  if (response.status === 204) {
    return undefined as T
  }
  return response.json() as Promise<T>
}

export const api = {
  get: <T>(url: string) => request<T>(url),
  getWith: <T>(url: string, headers: Record<string, string>) => request<T>(url, { headers }),
  postWith: <T>(url: string, headers: Record<string, string>) => request<T>(url, { method: 'POST', headers }),
  post: <T>(url: string, body: unknown) =>
    request<T>(url, { method: 'POST', body: JSON.stringify(body) }),
  postFile: <T>(url: string, file: File, fields?: Record<string, string>) => {
    const body = new FormData()
    for (const [key, value] of Object.entries(fields ?? {})) {
      body.append(key, value)
    }
    body.append('file', file)
    return requestForm<T>(url, body)
  },
  postForm: <T>(url: string, body: FormData) => requestForm<T>(url, body),
  put: <T>(url: string, body: unknown) =>
    request<T>(url, { method: 'PUT', body: JSON.stringify(body) }),
  delete: <T = void>(url: string) => request<T>(url, { method: 'DELETE' }),
}

/**
 * 上传大文件并报告进度（车内全景视频可达几 GB，fetch 拿不到上传进度）。
 * onProgress 收到 0–1。错误信息和 api 其他方法一样取 ProblemDetails 的 detail。
 */
export function uploadWithProgress<T>(url: string, file: File, onProgress: (ratio: number) => void): Promise<T> {
  const body = new FormData()
  body.append('file', file)
  return uploadFormWithProgress<T>(url, body, onProgress)
}

/** 同上，自己组表单（车外 360 一次传几百张画面）。 */
export function uploadFormWithProgress<T>(url: string, body: FormData, onProgress: (ratio: number) => void): Promise<T> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest()
    xhr.open('POST', withLang(url))
    xhr.withCredentials = true
    xhr.setRequestHeader('Accept-Language', currentLang())
    xhr.upload.onprogress = (e) => e.lengthComputable && onProgress(e.loaded / e.total)
    xhr.onload = () => {
      if (xhr.status >= 200 && xhr.status < 300) resolve(JSON.parse(xhr.responseText) as T)
      else reject(new Error(readProblem(xhr.responseText) || `${xhr.status} ${xhr.statusText}`))
    }
    xhr.onerror = () => reject(new Error(currentLang() === 'en' ? 'Upload interrupted. Check the connection and try again.' : '上传中断，请检查网络后重试'))
    xhr.send(body)
  })
}
