import type { T } from '../i18n'
import type { Car } from '../types'

// 用关键词规则模拟 AI 选车（中英文都认）。以后换成后端调用 Claude Haiku，
// 输入行程描述和车辆清单，输出同样的结构（车辆 + 分数 + 理由）。

export type Recommendation = { car: Car; score: number; reasons: string[]; fits: boolean }

export function recommend(text: string, cars: Car[], t: T): Recommendation[] {
  const pax = Number(text.match(/(\d+)\s*(个|位)?\s*(人|people|persons|adults|pax)/i)?.[1] ?? 0)
  const snow = /雪|滑雪|冬|山口|米尔福德|milford|ski|snow|winter|pass/i.test(text) || /(^|\D)([5-9]|10)\s*月/.test(text) || /\b(may|june|july|august|september|october)\b/i.test(text)
  const luggage = /箱|行李|luggage|suitcase|bags?\b/i.test(text)
  const budget = /省油|便宜|预算|省钱|cheap|budget|economical/i.test(text)
  const gravel = /碎石|越野|gravel|off-?road/i.test(text)

  return cars
    .map((car) => {
      let score = 0
      const reasons: string[] = []
      const fits = pax <= car.seats
      if (pax) {
        if (fits) { score += 10; reasons.push(t(`${car.seats} 座够 ${pax} 人`, `${car.seats} seats fits ${pax}`)) }
        else reasons.push(t(`只有 ${car.seats} 座，坐不下`, `Only ${car.seats} seats, not enough`))
      }
      if (snow) {
        if (car.snowChains) { score += 20; reasons.push(t('随车配雪链，适合冬季山路', 'Snow chains supplied, good for winter mountain roads')) }
        else { score -= 10; reasons.push(t('没配雪链，冬季山口不建议', 'No snow chains, not advised for alpine passes in winter')) }
      }
      if (luggage) { score += car.bags * 3; reasons.push(t(`能放 ${car.bags} 个大箱`, `Takes ${car.bags} large suitcases`)) }
      if (budget) { score += (150 - car.dailyRate) / 5; reasons.push(t(`日租 $${car.dailyRate}`, `$${car.dailyRate} per day`)) }
      if (gravel) reasons.push(t('所有车的保单都不赔碎石路', 'No car\'s insurance covers gravel roads'))
      if (reasons.length === 0) reasons.push(t(`${car.seats} 座 · $${car.dailyRate}/天`, `${car.seats} seats · $${car.dailyRate}/day`))
      return { car, score, reasons, fits }
    })
    .sort((a, b) => Number(b.fits) - Number(a.fits) || b.score - a.score)
}
