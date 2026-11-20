import { createContext, useContext, useState, type ReactNode } from 'react'
import type { Car, IntentDraft } from './types'
import { addDays, localDate } from './lib/dates'
import { placeLabel } from './lib/places'

// 租赁意向草稿只存在页面内存里：按车辆分开，刷新页面后清空。
// 租客信息不落本地存储，也不发服务器（第一版没有后端）。

type Drafts = {
  get: (carId: string) => IntentDraft | undefined
  set: (carId: string, draft: IntentDraft) => void
}

const DraftsContext = createContext<Drafts | null>(null)

export function IntentDraftsProvider({ children }: { children: ReactNode }) {
  const [drafts, setDrafts] = useState<Record<string, IntentDraft>>({})
  const value: Drafts = {
    get: (carId) => drafts[carId],
    set: (carId, draft) => setDrafts((all) => ({ ...all, [carId]: draft })),
  }
  return <DraftsContext.Provider value={value}>{children}</DraftsContext.Provider>
}

export function useIntentDrafts(): Drafts {
  const ctx = useContext(DraftsContext)
  if (!ctx) throw new Error('useIntentDrafts 必须在 IntentDraftsProvider 里使用')
  return ctx
}

export function newDraft(car: Car): IntentDraft {
  const start = addDays(localDate(new Date()), 14)
  return {
    start, startTime: '10:00', end: addDays(start, car.minDays + 4), endTime: '10:00',
    pickup: placeLabel(car.pickups[0]), return: placeLabel(car.returns[0]),
    passengers: 2, route: '',
    hirerName: '', hirerAddress: '', hirerNzAddress: '', hirerPhone: '', hirerEmail: '',
    driverIsHirer: true, driverName: '', driverAddress: '', driverPhone: '',
    dob: '', licenceNo: '', licenceExpiry: '', licenceCountry: '', licenceClass: '', licenceYears: '',
    licenceNotEnglish: false, hasTranslation: false, otherDrivers: '', selfDriveOnly: false,
  }
}
