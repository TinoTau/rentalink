import { Link, Navigate, useParams } from 'react-router-dom'
import { ContractSheets } from '../contract/ContractSheets'
import { PageHeader } from '../components/PageHeader'
import { useToast } from '../components/toast'
import { findCar, ownerOf } from '../data/sampleCars'
import { useIntentDrafts } from '../intentDrafts'
import { quote } from '../lib/eligibility'

export function ContractPage() {
  const car = findCar(useParams().carId)
  const drafts = useIntentDrafts()
  const toast = useToast()
  if (!car) return <Navigate to="/" replace />
  const draft = drafts.get(car.id)
  // 没有意向（例如刷新了页面）就回到意向页重新填写。
  if (!draft) return <Navigate to={`/cars/${car.id}/intent`} replace />
  const owner = ownerOf(car)
  const q = quote(car, draft)

  return (
    <div className="page">
      <PageHeader
        title="租赁合同"
        sub={`${car.name} · ${q.days} 天 · $${q.total.toLocaleString()} NZD`}
        actions={<Link className="chip" to={`/cars/${car.id}/intent`}>‹ 修改</Link>}
      />
      <main>
        <div className="flag warn">请打印全部 4 页带到取车点。签名、里程、油量、车况记录、驾照核验都在车主处当面填写，费用当面支付。</div>
        <div className="bar">
          <button className="btn" onClick={() => window.print()}>打印 / 存为 PDF</button>
          <button className="btn ghost" onClick={() => toast(`第一版还没有后端：正式版会把意向和合同 PDF 发邮件给 ${owner.name}`)}>提交意向给车主</button>
        </div>
        <ContractSheets car={car} owner={owner} d={draft} />
        <p className="hint">蓝字是按你的意向和车辆资料预填的内容，打印出来是黑字。空白处留给当面填写。</p>
      </main>
    </div>
  )
}
