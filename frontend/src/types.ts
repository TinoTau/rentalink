// 接口数据的类型由后端 OpenAPI 生成（src/api/generated/，npm run api:types），这里只起别名，不手写第二套。
// 下面另有几样纯前端的视图模型：租赁意向表单、检查结果、全景查看器的输入。
import type {
  CarDto,
  CarPhotoDto,
  ComplianceItemDto,
  DocumentDto,
  DocumentKindDto,
  HandoverDto,
  InsuranceDto,
  OwnerCarDto,
  OwnerCarSummaryDto,
  OwnerDto,
  PhotoAngleDto,
  PlaceDto,
  RegistrationGuideDto,
  SessionUserDto,
  TourCaptureDto,
  TourNodeDto,
  TourStateDto,
  LicenceUploadDto,
  RentalRequestDto,
  RentalRequestSummaryDto,
  RenterDto,
  RenterSummaryDto,
  RenterRecordDto,
  NewRenterRecordDto,
} from './api/generated'

/** 租户能看到的车都有保单（没有保单不能上架），所以这里 insurance 不为空。 */
export type Car = Omit<CarDto, 'insurance'> & { insurance: InsuranceDto }
export type LicenceUpload = LicenceUploadDto
export type RentalRequest = RentalRequestDto
export type RentalRequestSummary = RentalRequestSummaryDto
export type Renter = RenterDto
export type RenterSummary = RenterSummaryDto
export type RenterRecord = RenterRecordDto
export type NewRenterRecord = NewRenterRecordDto
export type Owner = OwnerDto
export type Place = PlaceDto
export type Photo = CarPhotoDto
export type TourNode = TourNodeDto
export type SessionUser = SessionUserDto
export type OwnerCar = OwnerCarDto
export type OwnerCarSummary = OwnerCarSummaryDto
export type ComplianceItem = ComplianceItemDto
export type CarDocument = DocumentDto
export type DocumentKind = DocumentKindDto
export type PhotoAngle = PhotoAngleDto
export type RegistrationGuide = RegistrationGuideDto
export type Handover = HandoverDto
export type TourState = TourStateDto
export type TourCapture = TourCaptureDto

export type CarType = 'SUV' | 'MPV' | '小型车'

// 租赁意向表单。日期用 YYYY-MM-DD，时间用 HH:mm，都是新西兰当地时间。
export type IntentDraft = {
  start: string
  startTime: string
  end: string
  endTime: string
  pickup: string // placeKey(Place)：地点英文名
  return: string // placeKey(Place)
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
  /** 同意把驾照和租车信息提供给车主、用车情况在本网站车主之间共享。 */
  consent: boolean
  /** 拍驾照后服务器给的申请 id 和凭据（租户不登录）；提交后得到编号。 */
  requestId: string
  secret: string
  licence: LicenceUploadDto | null
  reference: string
}

export type CheckLevel = 'ok' | 'warn' | 'bad'
/** field：不符合时跳到哪一项（申请页用）。 */
export type Check = { level: CheckLevel; text: string; field?: string }
