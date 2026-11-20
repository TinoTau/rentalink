import type { Car, Check, IntentDraft } from '../types'
import { ageOn, hireDays } from './dates'
import { findReturn } from './places'

export type Quote = { days: number; hire: number; oneWayFee: number; total: number }

export function quote(car: Car, d: IntentDraft): Quote {
  const days = hireDays(d.start, d.startTime, d.end, d.endTime)
  const hire = days * car.dailyRate
  const oneWayFee = findReturn(car, d.return).fee
  return { days, hire, oneWayFee, total: hire + oneWayFee }
}

// 每条规则独立判断，结果按顺序排成一张清单；有 bad 就不能生成合同。
export function checkIntent(car: Car, d: IntentDraft): Check[] {
  const checks: Check[] = []
  const days = hireDays(d.start, d.startTime, d.end, d.endTime)

  if (days === 0) checks.push({ level: 'bad', text: '还车时间要晚于取车时间' })
  else if (days < car.minDays) checks.push({ level: 'bad', text: `这台车最少租 ${car.minDays} 天` })

  if (d.dob) {
    const age = ageOn(d.dob, d.start)
    checks.push(
      age >= car.minAge
        ? { level: 'ok', text: `主驾驶人取车时 ${age} 岁，满足 ${car.minAge} 岁要求` }
        : { level: 'bad', text: `主驾驶人取车时 ${age} 岁，这台车要求 ${car.minAge} 岁以上` },
    )
    if (age < 25 && car.insurance.extraExcess) checks.push({ level: 'warn', text: `25 岁以下：${car.insurance.extraExcess}` })
  }

  if (d.licenceYears !== '') {
    checks.push(
      Number(d.licenceYears) >= car.minLicenceYears
        ? { level: 'ok', text: `持照 ${d.licenceYears} 年，满足要求` }
        : { level: 'bad', text: `这台车要求持照满 ${car.minLicenceYears} 年` },
    )
  }

  if (d.licenceExpiry && d.licenceExpiry < d.end) checks.push({ level: 'bad', text: '驾照在还车前到期' })
  if (d.licenceNotEnglish && !d.hasTranslation) checks.push({ level: 'bad', text: '非英文驾照须带 NZTA 认可的英文翻译或国际驾照（IDP）' })
  if (d.passengers > car.seats) checks.push({ level: 'bad', text: `人数超过 ${car.seats} 座` })

  if (/北岛|渡轮|惠灵顿|奥克兰|ferry|wellington|auckland/i.test(d.route)) checks.push({ level: 'bad', text: '这台车不可跨岛' })
  if (/米尔福德|milford|山口|pass|滑雪|雪/i.test(d.route) && !car.snowChains) checks.push({ level: 'warn', text: '路线可能遇冰雪，这台车没有配雪链' })
  if (/碎石|skippers|gravel/i.test(d.route)) checks.push({ level: 'warn', text: '保单不赔碎石路，请改走封闭道路' })

  return checks
}

const required: { key: keyof IntentDraft; label: string }[] = [
  { key: 'hirerName', label: '租客姓名' },
  { key: 'hirerAddress', label: '常住地址' },
  { key: 'hirerPhone', label: '电话' },
  { key: 'hirerEmail', label: '邮箱' },
  { key: 'dob', label: '出生日期' },
  { key: 'licenceNo', label: '驾照号码' },
  { key: 'licenceExpiry', label: '驾照到期日' },
  { key: 'licenceCountry', label: '签发国家 / 州' },
  { key: 'licenceYears', label: '持照年数' },
]

export function missingFields(d: IntentDraft): { key: keyof IntentDraft; label: string }[] {
  const missing = required.filter((f) => String(d[f.key]).trim() === '')
  if (!d.driverIsHirer && d.driverName.trim() === '') missing.push({ key: 'driverName', label: '主驾驶人姓名' })
  return missing
}
