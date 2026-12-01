import { useState } from 'react'
import { Link, Navigate, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { carsApi } from '../api/cars'
import { ContractSheets, type ContractData } from '../contract/ContractSheets'
import { downloadContractPdf } from '../contract/downloadPdf'
import { PageHeader } from '../components/PageHeader'
import { useToast } from '../components/toast'
import { useCar } from '../lib/useCar'
import { useLoad } from '../lib/useLoad'
import { Loading } from '../components/Loading'
import { useLang } from '../i18n'
import { newDraft, useIntentDrafts } from '../intentDrafts'
import { quote } from '../lib/eligibility'
import type { Car, Owner } from '../types'

// 租客的合同页。提交过的申请从服务器取（链接带 r = 申请 id、s = 凭据，刷新、换设备都能打开）；
// 没提交的（例如刚填完还在页面里）用页面内存里的草稿。
export function ContractPage() {
  const { carId = '' } = useParams()
  const [params] = useSearchParams()
  const { car, error } = useCar(carId)
  const drafts = useIntentDrafts()
  const { t } = useLang()
  const requestId = params.get('r')
  const secret = params.get('s')
  const navigate = useNavigate()
  const toast = useToast()
  const [withdrawn, setWithdrawn] = useState(false)
  const { data: sent, error: sentError } = useLoad(
    () => (requestId && secret ? carsApi.myRequest(carId, requestId, secret) : Promise.resolve(null)),
    [carId, requestId, secret],
  )

  if (error) return <Navigate to="/" replace />
  if (!car || (requestId && !sent && !sentError)) return <Loading />
  if (sentError) return <div className="page"><main><div className="flag bad">{t('这个合同链接打不开（链接不完整或申请已删除）。', 'This agreement link can\'t be opened (incomplete link or the request was removed).')}</div></main></div>

  const draft = drafts.get(car.id)
  const data: ContractData | undefined = sent ? { ...sent.intent, reference: sent.reference, translation: sent.translation, longTerm: sent.longTerm } : draft
  // 没有意向（例如刷新了页面）就回到意向页重新填写。
  if (!data) return <Navigate to={`/cars/${car.id}/intent`} replace />

  const isWithdrawn = withdrawn || sent?.status === 'withdrawn'
  // 新申请、已接受（还没开始交车）可以自己取消；没提交的草稿随时可以取消
  const canCancel = !isWithdrawn && (sent ? ['new', 'accepted'].includes(sent.status) : true)
  const cancel = async () => {
    const id = requestId ?? draft?.requestId
    const key = secret ?? draft?.secret
    if (id && key) await carsApi.cancelRequest(car.id, id, key)
    drafts.set(car.id, newDraft(car)) // 填过的内容清掉，下次重新填
    setWithdrawn(true)
    toast(sent ? t('申请已取消，车主会看到', 'Request cancelled; the owner will see this') : t('已取消，填写的内容和驾照照片都已删除', 'Cancelled; your details and licence photos were deleted'))
    navigate(`/cars/${car.id}`, { replace: true })
  }

  return (
    <ContractView
      car={car}
      owner={car.owner}
      d={data}
      back={<Link className="chip" to={sent ? `/cars/${car.id}` : `/cars/${car.id}/intent`}>‹ {sent ? t('车辆', 'Car') : t('修改', 'Edit')}</Link>}
      cancel={canCancel && <CancelButton sent={!!sent} onConfirm={cancel} />}
      onDownloaded={sent && requestId && secret && !isWithdrawn ? () => carsApi.contractDownloaded(car.id, requestId, secret) : undefined}
      banner={isWithdrawn ? <div className="flag bad">{t(
        `这份申请（编号 ${sent?.reference ?? ''}）已经取消。想再租请重新填写申请。`,
        `This request (reference ${sent?.reference ?? ''}) was cancelled. To hire again, please send a new request.`,
      )}</div> : sent && <div className="flag good">{t(
        `申请已发给车主 ${car.owner.name}，编号 ${sent.reference}（${sent.statusText}）。车主看过后会用电话或邮件联系你。请收藏这个页面，以后可以再打开合同。`,
        `Your request was sent to ${car.owner.name} (reference ${sent.reference}, ${sent.statusText}). The owner will contact you by phone or email. Bookmark this page to open the agreement again later.`,
      )}</div>}
    />
  )
}

/** 合同预览 + 下载 PDF / 打印。租客和车主共用。 */
/** onDownloaded：下载或打印后调用（录入车主的登记簿），出错不影响下载。 */
export function ContractView({ car, owner, d, back, banner, cancel, onDownloaded }: {
  car: Car; owner: Owner; d: ContractData; back: React.ReactNode; banner?: React.ReactNode; cancel?: React.ReactNode; onDownloaded?: () => Promise<unknown>
}) {
  const downloaded = () => { onDownloaded?.().catch(() => undefined) }
  const { t } = useLang()
  const toast = useToast()
  const [busy, setBusy] = useState(false)
  const q = quote(car, d)
  const fileName = `Rental-agreement-${d.reference || car.plate}.pdf`
  const download = async () => {
    setBusy(true)
    try {
      await downloadContractPdf(fileName)
      downloaded()
    } catch (err) {
      toast(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="page">
      <PageHeader
        title={t('租赁合同', 'Rental agreement')}
        sub={`${car.name} · ${t(`${q.days} 天`, `${q.days} days`)} · $${q.total.toLocaleString()} NZD${d.reference ? ` · ${d.reference}` : ''}`}
        actions={back}
      />
      <main>
        {banner}
        <div className="flag warn">{t(
          '下载 PDF 打印全部 4 页，取车时双方当面签字。签名、日期、里程、油量、车况记录、驾照核验都留空当面填写，费用当面支付。',
          'Download the PDF and print all 4 pages; both parties sign in person at pick-up. Signatures, dates, odometer, fuel, condition report and licence check are left blank to fill in person, and you pay in person.',
        )}</div>
        <div className="bar">
          <button className="btn" disabled={busy} onClick={download}>{busy ? t('正在生成 PDF…', 'Creating the PDF…') : t('下载 PDF', 'Download PDF')}</button>
          <button className="btn ghost" onClick={() => { downloaded(); window.print() }}>{t('直接打印', 'Print')}</button>
          <a className="btn ghost" href={`tel:${owner.phone}`}>{t(`联系车主 ${owner.phone}`, `Call the owner ${owner.phone}`)}</a>
        </div>
        {cancel}
        <ContractSheets car={car} owner={owner} d={d} />
        <p className="hint">{t('蓝字是按申请和车辆资料预填的内容，PDF 和打印出来是黑字。空白处留给当面填写。', 'Blue text is pre-filled from the request and the car details; it is black in the PDF and on paper. Blanks are filled in person.')}</p>
      </main>
    </div>
  )
}

/** 取消申请：先点「取消申请」，再确认一次，免得误点。 */
function CancelButton({ sent, onConfirm }: { sent: boolean; onConfirm: () => Promise<void> }) {
  const { t } = useLang()
  const toast = useToast()
  const [asking, setAsking] = useState(false)
  const [busy, setBusy] = useState(false)
  const confirm = async () => {
    setBusy(true)
    try {
      await onConfirm()
    } catch (err) {
      toast(err instanceof Error ? err.message : String(err))
      setBusy(false)
    }
  }
  if (!asking) {
    return <div className="bar cancel-bar"><button className="btn ghost danger" onClick={() => setAsking(true)}>{sent ? t('取消申请', 'Cancel request') : t('取消', 'Cancel')}</button></div>
  }
  return (
    <div className="flag warn cancel-bar">
      <div>{sent
        ? t('确定取消这份申请吗？车主会看到你已取消，合同作废。', 'Cancel this request? The owner will see that you cancelled, and the agreement is void.')
        : t('确定取消吗？填写的内容和上传的驾照照片都会删除。', 'Cancel? Your details and the licence photos you uploaded will be deleted.')}</div>
      <div className="bar">
        <button className="btn danger" disabled={busy} onClick={confirm}>{busy ? t('正在取消…', 'Cancelling…') : t('确定取消', 'Yes, cancel')}</button>
        <button className="btn ghost" disabled={busy} onClick={() => setAsking(false)}>{t('不取消', 'Keep it')}</button>
      </div>
    </div>
  )
}
