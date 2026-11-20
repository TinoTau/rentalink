import type { Car, Place } from '../types'

export function placeLabel(p: Place): string {
  return p.fee ? `${p.zh}（异地还车 +$${p.fee}）` : p.zh
}

export function findReturn(car: Car, label: string): Place {
  const place = car.returns.find((p) => placeLabel(p) === label)
  if (!place) throw new Error(`还车地点「${label}」不在车辆 ${car.id} 的列表里`)
  return place
}

export function findPickup(car: Car, label: string): Place {
  const place = car.pickups.find((p) => placeLabel(p) === label)
  if (!place) throw new Error(`取车地点「${label}」不在车辆 ${car.id} 的列表里`)
  return place
}
