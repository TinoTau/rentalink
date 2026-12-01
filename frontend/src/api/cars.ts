import { api } from './client'
import type { Car, IntentDraft, LicenceUpload } from '../types'
import type { RenterRequestViewDto, RentalIntent, RequestSubmittedDto } from './generated'

/** 租户看到的车辆：只有已上架、资料都有效的车。 */
export const carsApi = {
  list: () => api.get<Car[]>('/api/cars'),
  get: (carId: string) => api.get<Car>(`/api/cars/${carId}`),
  /** 驾照文件（1–4 个照片或 PDF）：AI 读出内容，返回申请 id 和凭据（提交时带上）。 */
  uploadLicence: (carId: string, files: File[]) => {
    const body = new FormData()
    for (const f of files) body.append('files', f)
    return api.postForm<LicenceUpload>(`/api/cars/${carId}/requests/licence`, body)
  },
  submitRequest: (carId: string, d: IntentDraft) => {
    const intent: RentalIntent = {
      start: d.start, startTime: d.startTime, end: d.end, endTime: d.endTime, pickup: d.pickup, return: d.return, passengers: d.passengers,
      route: d.route, hirerName: d.hirerName, hirerAddress: d.hirerAddress, hirerNzAddress: d.hirerNzAddress, hirerPhone: d.hirerPhone,
      hirerEmail: d.hirerEmail, driverIsHirer: d.driverIsHirer, driverName: d.driverName, driverAddress: d.driverAddress, driverPhone: d.driverPhone,
      dob: d.dob, licenceNo: d.licenceNo, licenceExpiry: d.licenceExpiry, licenceCountry: d.licenceCountry, licenceClass: d.licenceClass,
      licenceYears: d.licenceYears, licenceNotEnglish: d.licenceNotEnglish, hasTranslation: d.hasTranslation, otherDrivers: d.otherDrivers,
      selfDriveOnly: d.selfDriveOnly, consent: d.consent,
    }
    return api.post<RequestSubmittedDto>(`/api/cars/${carId}/requests/${d.requestId}/submit`, { secret: d.secret, intent })
  },
  /** 租户重新打开自己提交过的申请（合同页）。 */
  myRequest: (carId: string, id: string, secret: string) =>
    api.getWith<RenterRequestViewDto>(`/api/cars/${carId}/requests/${id}`, { 'X-Request-Secret': secret }),
  /** 租户下载 / 打印了合同：这次租赁录入车主的登记簿。 */
  contractDownloaded: (carId: string, id: string, secret: string) =>
    api.postWith<void>(`/api/cars/${carId}/requests/${id}/contract-downloaded`, { 'X-Request-Secret': secret }),
  /** 租户取消申请：没提交的草稿连驾照文件删掉（返回空）；已提交的改成「租户已取消」。 */
  cancelRequest: (carId: string, id: string, secret: string) =>
    api.postWith<RenterRequestViewDto | undefined>(`/api/cars/${carId}/requests/${id}/cancel`, { 'X-Request-Secret': secret }),
}
