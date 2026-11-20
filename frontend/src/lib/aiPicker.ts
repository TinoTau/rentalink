import type { Car } from '../types'

// 第一版用关键词规则模拟 AI 选车。正式版由后端调用 Claude Haiku / OpenAI mini 档模型，
// 输入行程描述和车辆清单，输出同样的结构（车辆 + 分数 + 理由）。

export type Recommendation = { car: Car; score: number; reasons: string[]; fits: boolean }

export function recommend(text: string, cars: Car[]): Recommendation[] {
  const pax = Number(text.match(/(\d+)\s*个?\s*(人|位)/)?.[1] ?? 0)
  const snow = /雪|滑雪|冬|山口|米尔福德|milford/i.test(text) || /(^|\D)([5-9]|10)\s*月/.test(text)
  const luggage = /箱|行李/.test(text)
  const budget = /省油|便宜|预算|省钱/.test(text)
  const gravel = /碎石|越野|gravel/i.test(text)

  return cars
    .map((car) => {
      let score = 0
      const reasons: string[] = []
      const fits = pax <= car.seats
      if (pax) {
        if (fits) { score += 10; reasons.push(`${car.seats} 座够 ${pax} 人`) }
        else reasons.push(`只有 ${car.seats} 座，坐不下`)
      }
      if (snow) {
        if (car.snowChains) { score += 20; reasons.push('四驱、随车配雪链，适合冬季山路') }
        else { score -= 10; reasons.push('没配雪链，冬季山口不建议') }
      }
      if (luggage) { score += car.bags * 3; reasons.push(`能放 ${car.bags} 个大箱`) }
      if (budget) { score += (150 - car.dailyRate) / 5; reasons.push(`日租 $${car.dailyRate}，${car.fuel}`) }
      if (gravel) reasons.push('所有车的保单都不赔碎石路')
      if (reasons.length === 0) reasons.push(`${car.seats} 座 · ${car.fuel} · $${car.dailyRate}/天`)
      return { car, score, reasons, fits }
    })
    .sort((a, b) => Number(b.fits) - Number(a.fits) || b.score - a.score)
}
