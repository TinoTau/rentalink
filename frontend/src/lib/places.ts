import type { Lang } from '../i18n'
import type { Car, Place } from '../types'

// 意向里记地点的英文名（不随语言开关变），显示时按语言加上异地还车费。

export function placeKey(p: Place): string {
  return p.en
}

export function placeName(p: Place, lang: Lang): string {
  return lang === 'en' ? p.en : p.zh
}

export function placeLabel(p: Place, lang: Lang): string {
  const name = placeName(p, lang)
  if (!p.fee) return name
  return lang === 'en' ? `${name} (one-way fee +$${p.fee})` : `${name}（异地还车 +$${p.fee}）`
}

export function findReturn(car: Car, key: string): Place {
  const place = car.returns.find((p) => placeKey(p) === key)
  if (!place) throw new Error(`Return location "${key}" is not offered for car ${car.id}`)
  return place
}

export function findPickup(car: Car, key: string): Place {
  const place = car.pickups.find((p) => placeKey(p) === key)
  if (!place) throw new Error(`Pick-up location "${key}" is not offered for car ${car.id}`)
  return place
}
