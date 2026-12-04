import { api, uploadFormWithProgress, uploadWithProgress } from './client'
import type { CarInputDto, HireRegisterDto, HireRegisterRowDto, LoginDto, NewCarDto, ProfileDto, RegisterDto, SpinStateDto } from './generated'
import type {
  CarDocument,
  Handover,
  NewRenterRecord,
  RentalRequest,
  RentalRequestSummary,
  Renter,
  RenterSummary,
  OwnerCar,
  OwnerCarSummary,
  Photo,
  RegistrationGuide,
  SessionUser,
  TourState,
} from '../types'

/** 车主账户。租户不登录。 */
export const authApi = {
  me: () => api.get<SessionUser>('/api/auth/me'),
  login: (body: LoginDto) => api.post<SessionUser>('/api/auth/login', body),
  register: (body: RegisterDto) => api.post<SessionUser>('/api/auth/register', body),
  logout: () => api.post<void>('/api/auth/logout', {}),
  updateProfile: (body: ProfileDto) => api.put<SessionUser>('/api/auth/profile', body),
  changePassword: (current: string, password: string) => api.put<void>('/api/auth/password', { current, password }),
}

/** 车主管理自己的车：资料拍照识别、外观照片、车内全景、交接。 */
export const ownerApi = {
  guide: () => api.get<RegistrationGuide>('/api/owner/guide'),
  cars: () => api.get<OwnerCarSummary[]>('/api/owner/cars'),
  createCar: (body: NewCarDto) => api.post<OwnerCar>('/api/owner/cars', body),
  car: (carId: string) => api.get<OwnerCar>(`/api/owner/cars/${carId}`),
  updateCar: (carId: string, body: CarInputDto) => api.put<OwnerCar>(`/api/owner/cars/${carId}`, body),
  /** 车主点「翻译成英文」：返回补好英文的表单，不保存。 */
  translateCar: (carId: string, body: CarInputDto) => api.post<CarInputDto>(`/api/owner/cars/${carId}/translate`, body),

  /** 车辆资料（scope = car）或车主本人资料（scope = owner，carId 不传）。 */
  uploadDocument: (kind: string, file: File, carId?: string) =>
    api.postFile<CarDocument>(carId ? `/api/owner/cars/${carId}/documents/${kind}` : `/api/owner/documents/${kind}`, file),
  ownerDocuments: () => api.get<CarDocument[]>('/api/owner/documents'),
  confirmDocument: (documentId: string, fields: Record<string, string | null>) =>
    api.put<CarDocument>(`/api/owner/documents/${documentId}/confirm`, { fields }),

  uploadListingPhoto: (carId: string, angle: string, file: Blob) =>
    api.postFile<Photo>(`/api/owner/cars/${carId}/photos/${angle}`, asFile(file)),

  handovers: (carId: string) => api.get<Handover[]>(`/api/owner/cars/${carId}/handovers`),
  createHandover: (carId: string, renterName: string) =>
    api.post<Handover>(`/api/owner/cars/${carId}/handovers`, { renterName }),

  tour: (carId: string) => api.get<TourState>(`/api/owner/cars/${carId}/tour`),
  /** 一次传一段视频；几段一起选时逐段上传。拍的是哪个位置由后台 AI 判断。 */
  /** 车外 360 */
  spin: (carId: string) => api.get<SpinStateDto>(`/api/owner/cars/${carId}/spin`),
  uploadSpin: (carId: string, frames: Blob[], onProgress: (ratio: number) => void) => {
    const body = new FormData()
    frames.forEach((f, i) => body.append('frames', f, `${String(i).padStart(3, '0')}.jpg`))
    return uploadFormWithProgress<SpinStateDto>(`/api/owner/cars/${carId}/spin`, body, onProgress)
  },
  deleteSpin: (carId: string) => api.delete<SpinStateDto>(`/api/owner/cars/${carId}/spin`),
  uploadTour: (carId: string, file: File, onProgress: (ratio: number) => void) =>
    uploadWithProgress<TourState>(`/api/owner/cars/${carId}/tour`, file, onProgress),
  deleteTour: (carId: string, captureId: string) => api.delete(`/api/owner/cars/${carId}/tour/${captureId}`),
  /** AI 认错位置时车主改正，改完后台重新生成漫游。 */
  setTourZone: (carId: string, captureId: string, zone: string) => api.put<TourState>(`/api/owner/cars/${carId}/tour/${captureId}/zone`, { zone }),
}

/** 交接拍照：拿到链接就能拍，不登录。 */
export const handoverApi = {
  get: (handoverId: string) => api.get<Handover>(`/api/handovers/${handoverId}`),
  upload: (handoverId: string, stage: string, angle: string, file: Blob) =>
    api.postFile<Photo>(`/api/handovers/${handoverId}/photos/${stage}/${angle}`, asFile(file)),
  /** 双方当面确认油量（0–8 格），AI 读的不对就改。 */
  confirmFuel: (handoverId: string, photoId: string, eighths: number) =>
    api.put<Photo>(`/api/handovers/${handoverId}/photos/${photoId}/fuel`, { eighths }),
}

/** 租车申请（自己车的）和租户库（本网站车主共享）。 */
export const requestsApi = {
  list: () => api.get<RentalRequestSummary[]>('/api/owner/requests'),
  get: (id: string) => api.get<RentalRequest>(`/api/owner/requests/${id}`),
  setStatus: (id: string, status: string, note?: string) => api.put<RentalRequest>(`/api/owner/requests/${id}/status`, { status, note }),
  startHandover: (id: string) => api.post<RentalRequest>(`/api/owner/requests/${id}/handover`, {}),
  /** 车主下载 / 打印了合同：这次租赁录入登记簿。 */
  contractDownloaded: (id: string) => api.post<void>(`/api/owner/requests/${id}/contract-downloaded`, {}),
  /** 车辆与租户登记簿。 */
  register: () => api.get<HireRegisterDto>('/api/owner/register'),
  /** 登记簿一行的备注（空白删除）。 */
  setRegisterNote: (requestId: string, note: string) => api.put<HireRegisterRowDto>(`/api/owner/register/${requestId}/note`, { note }),
  renters: () => api.get<RenterSummary[]>('/api/owner/renters'),
  renter: (id: string) => api.get<Renter>(`/api/owner/renters/${id}`),
  addRecord: (renterId: string, body: NewRenterRecord) => api.post<Renter>(`/api/owner/renters/${renterId}/records`, body),
  deleteRecord: (renterId: string, recordId: string) => api.delete<Renter>(`/api/owner/renters/${renterId}/records/${recordId}`),
}

/** 相机拍下的是 Blob，上传要带文件名。 */
function asFile(file: Blob) {
  return file instanceof File ? file : new File([file], 'photo.jpg', { type: file.type || 'image/jpeg' })
}
