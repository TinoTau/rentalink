import type { T } from '../i18n'
import type { Car, Check, IntentDraft } from '../types'
import { ageOn, hireDays } from './dates'
import { findReturn } from './places'

export type Quote = { days: number; hire: number; oneWayFee: number; total: number }

export function quote(car: Car, d: Pick<IntentDraft, 'start' | 'startTime' | 'end' | 'endTime' | 'return'>): Quote {
  const days = hireDays(d.start, d.startTime, d.end, d.endTime)
  const hire = days * car.dailyRate
  const oneWayFee = findReturn(car, d.return).fee
  return { days, hire, oneWayFee, total: hire + oneWayFee }
}

// 每条规则独立判断，结果按顺序排成一张清单；有 bad 就不能生成合同。
export function checkIntent(car: Car, d: IntentDraft, t: T): Check[] {
  const checks: Check[] = []
  const days = hireDays(d.start, d.startTime, d.end, d.endTime)

  if (days === 0) checks.push({ level: 'bad', field: 'end', text: t('还车时间要晚于取车时间', 'Return must be after pick-up') })
  else if (days < car.minDays) checks.push({ level: 'bad', field: 'end', text: t(`这台车最少租 ${car.minDays} 天`, `Minimum hire for this car is ${car.minDays} days`) })

  if (d.dob) {
    const age = ageOn(d.dob, d.start)
    checks.push(
      age >= car.minAge
        ? { level: 'ok', text: t(`主驾驶人取车时 ${age} 岁，满足 ${car.minAge} 岁要求`, `Main driver will be ${age} at pick-up, meets the ${car.minAge}+ requirement`) }
        : { level: 'bad', field: 'dob', text: t(`主驾驶人取车时 ${age} 岁，这台车要求 ${car.minAge} 岁以上`, `Main driver will be ${age} at pick-up; this car needs ${car.minAge}+`) },
    )
    if (age < 25 && car.insurance.extraExcess) checks.push({ level: 'warn', text: t(`25 岁以下：${car.insurance.extraExcess}`, `Under 25: ${car.insurance.extraExcessEn ?? car.insurance.extraExcess}`) })
  }

  if (d.licenceYears !== '') {
    checks.push(
      Number(d.licenceYears) >= car.minLicenceYears
        ? { level: 'ok', text: t(`持照 ${d.licenceYears} 年，满足要求`, `Licence held ${d.licenceYears} years, OK`) }
        : { level: 'bad', field: 'licenceYears', text: t(`这台车要求持照满 ${car.minLicenceYears} 年`, `This car needs a licence held for ${car.minLicenceYears}+ years`) },
    )
  }

  if (d.licenceExpiry && d.licenceExpiry < d.end) checks.push({ level: 'bad', field: 'licenceExpiry', text: t('驾照在还车前到期', 'The licence expires before the return date') })
  if (d.licenceNotEnglish && !d.hasTranslation) checks.push({ level: 'bad', field: 'hasTranslation', text: t('非英文驾照须带 NZTA 认可的英文翻译或国际驾照（IDP）', 'A non-English licence needs an NZTA-approved translation or an International Driving Permit') })
  if (d.passengers > car.seats) checks.push({ level: 'bad', field: 'passengers', text: t(`人数超过 ${car.seats} 座`, `More people than the ${car.seats} seats`) })

  if (/北岛|渡轮|惠灵顿|奥克兰|ferry|wellington|auckland|north island/i.test(d.route)) checks.push({ level: 'bad', field: 'route', text: t('这台车不可跨岛', 'This car cannot go to the North Island') })
  if (/米尔福德|milford|山口|pass|滑雪|雪|ski|snow/i.test(d.route) && !car.snowChains) checks.push({ level: 'warn', text: t('路线可能遇冰雪，这台车没有配雪链', 'The route may have snow or ice and this car has no snow chains') })
  if (/碎石|skippers|gravel/i.test(d.route)) checks.push({ level: 'warn', text: t('保单不赔碎石路，请改走封闭道路', 'Insurance doesn\'t cover gravel roads. Please stay on sealed roads') })

  return checks
}

const required: { key: keyof IntentDraft; zh: string; en: string }[] = [
  { key: 'hirerName', zh: '租客姓名', en: 'Hirer name' },
  { key: 'hirerAddress', zh: '常住地址', en: 'Home address' },
  { key: 'hirerPhone', zh: '电话', en: 'Phone' },
  { key: 'hirerEmail', zh: '邮箱', en: 'Email' },
  { key: 'dob', zh: '出生日期', en: 'Date of birth' },
  { key: 'licenceNo', zh: '驾照号码', en: 'Licence number' },
  { key: 'licenceCountry', zh: '签发国家 / 州', en: 'Issuing country / state' },
]

export function missingFields(d: IntentDraft, t: T): { key: keyof IntentDraft; label: string }[] {
  const missing = required.filter((f) => String(d[f.key]).trim() === '').map((f) => ({ key: f.key, label: t(f.zh, f.en) }))
  if (!d.driverIsHirer && d.driverName.trim() === '') missing.push({ key: 'driverName', label: t('主驾驶人姓名', 'Main driver name') })
  return missing
}
