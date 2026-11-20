// 前端用到的业务模型。第一版没有后端，数据来自 src/data/sampleCars.ts。

export type Owner = {
  id: string
  name: string // 页面上显示的称呼
  fullName: string // 合同第 1 节的法定全名
  tradingName: string
  tsl: string // Transport Service Licence 编号
  address: string
  phone: string
  email: string
}

export type InsuranceSummary = {
  insurer: string
  policyRef: string
  coverType: string
  coversHire: boolean // 是否承保有偿出租用途，不承保的车不能上架
  cover: string
  excess: number // 基本免赔额（NZD / 次）
  extraExcess: string | null // 附加免赔，如 25 岁以下加收；null 表示没有
  extraExcessEn: string | null // 合同用的英文写法
  drivers: string
  exclusions: string[]
  pdf: string // 保单原文 PDF 的地址
  pages: { use: number; excess: number; drivers: number; exclusions: number }
}

// 车内全景里的功能说明点。yaw / pitch 是角度：yaw 0 为正前方、向右为正；pitch 向上为正。
// 只标功能，不标损伤（拍摄条件下划痕分辨不了）。
export type PanoramaSpot = { yaw: number; pitch: number; text: string }

// 漫游箭头：从这个机位走到另一个机位（to 为全景 id）。yaw 为目标所在方向（度），pitch 为箭头画在地上的位置。
// 同一组漫游的全景必须已对齐到同一个「前方」（yaw 0 = 车头方向），走动时朝向才不会跳。
export type PanoramaLink = { to: string; yaw: number; pitch?: number; label: string }

// kind：image 为全景照片（JPG），video 为全景视频（MP4，H.264）。都必须是 2:1 等距柱状投影。
// hiddenTab：只能通过漫游箭头走到的机位，不单独显示成标签。
export type Panorama = {
  id: string
  label: string
  kind: 'image' | 'video'
  src: string
  spots: PanoramaSpot[]
  links?: PanoramaLink[]
  hiddenTab?: true
  place?: string // 漫游里显示「现在在：…」用的位置名；不填就用 label
}

export type Photo = { src: string; label: string }

export type Place = { zh: string; en: string; fee: number } // fee：异地还车费，0 表示不收

export type CarType = 'SUV' | 'MPV' | '小型车'

export type Car = {
  id: string
  ownerId: string
  name: string
  make: string
  model: string
  year: number
  plate: string
  type: CarType
  seats: number
  bags: number
  fuel: string
  transmission: string
  drive: string
  color: string // 没有照片时，车辆示意图用的颜色
  photos: Photo[] // 外观照片，第一张做列表封面；为空时显示示意图
  panoramas: Panorama[] // 车内全景（车主用 Insta360 X5 拍），可以为空
  dailyRate: number
  minDays: number
  minAge: number
  minLicenceYears: number
  kmIncluded: { zh: string; en: string }
  extraKmRate: number
  fuelRule: string
  bond: number
  freeCancelDays: number
  pickups: Place[]
  returns: Place[]
  rules: string[]
  snowChains: boolean
  roadside: string
  insurance: InsuranceSummary
}

// 租赁意向表单。日期用 YYYY-MM-DD，时间用 HH:mm，都是新西兰当地时间。
export type IntentDraft = {
  start: string
  startTime: string
  end: string
  endTime: string
  pickup: string // placeLabel(Place)
  return: string // placeLabel(Place)
  passengers: number
  route: string
  hirerName: string
  hirerAddress: string
  hirerNzAddress: string
  hirerPhone: string
  hirerEmail: string
  driverIsHirer: boolean
  driverName: string
  driverAddress: string
  driverPhone: string
  dob: string
  licenceNo: string
  licenceExpiry: string
  licenceCountry: string
  licenceClass: string
  licenceYears: string
  licenceNotEnglish: boolean
  hasTranslation: boolean
  otherDrivers: string
  selfDriveOnly: boolean
}

export type CheckLevel = 'ok' | 'warn' | 'bad'
export type Check = { level: CheckLevel; text: string }
