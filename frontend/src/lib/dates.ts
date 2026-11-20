// 日期都按新西兰当地日期处理，用 YYYY-MM-DD 字符串，不经过 toISOString()（会转成 UTC 错一天）。

export function localDate(d: Date): string {
  const p = (n: number) => String(n).padStart(2, '0')
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`
}

export function addDays(date: string, days: number): string {
  const d = new Date(`${date}T00:00`)
  d.setDate(d.getDate() + days)
  return localDate(d)
}

// 租期天数：不满 24 小时按 1 天算。还车不晚于取车时返回 0。
export function hireDays(start: string, startTime: string, end: string, endTime: string): number {
  const ms = new Date(`${end}T${endTime}`).getTime() - new Date(`${start}T${startTime}`).getTime()
  return ms > 0 ? Math.ceil(ms / 86_400_000) : 0
}

export function ageOn(dob: string, on: string): number {
  const [by, bm, bd] = dob.split('-').map(Number)
  const [y, m, d] = on.split('-').map(Number)
  const hadBirthday = m > bm || (m === bm && d >= bd)
  return y - by - (hadBirthday ? 0 : 1)
}

// 合同用的 DD/MM/YYYY
export function nzDate(date: string): string {
  if (!date) return ''
  const [y, m, d] = date.split('-')
  return `${d}/${m}/${y}`
}
