import { Link } from 'react-router-dom'
import { requestsApi } from '../../api/owner'
import { Loading } from '../../components/Loading'
import { PageHeader } from '../../components/PageHeader'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import type { RentalRequestSummary } from '../../types'

// 车主：自己车的租车申请。新申请在最上面；每行有检查结果（最差一项）和这个人在租户库里的可靠程度。
export function OwnerRequestsPage() {
  const { t } = useLang()
  const { data, error } = useLoad(requestsApi.list, [])
  const groups: [string, (r: RentalRequestSummary) => boolean][] = [
    [t('新申请', 'New'), (r) => r.status === 'new'],
    [t('已接受', 'Accepted'), (r) => r.status === 'accepted'],
    [t('已结束', 'Closed'), (r) => !['new', 'accepted'].includes(r.status)],
  ]
  return (
    <div className="page">
      <PageHeader title={t('租车申请', 'Rental requests')} sub={t('租户提交的意向和驾照，AI 已整理好', 'Requests and licences from renters, summarised by the AI')}
        actions={<><Link className="chip" to="/owner/renters">{t('租户库', 'Renters')}</Link><Link className="chip" to="/owner/register">{t('登记簿', 'Register')}</Link><Link className="chip" to="/owner">‹ {t('我的车', 'My cars')}</Link></>} />
      <main>
        {error && <div className="flag bad">{error}</div>}
        {!data ? <Loading /> : data.length === 0 ? <p className="hint">{t('还没有租车申请。', 'No requests yet.')}</p> : groups.map(([title, match]) => {
          const rows = data.filter(match)
          return rows.length === 0 ? null : (
            <section key={title}>
              <h2 className="group-title">{title} <span className="muted">{rows.length}</span></h2>
              {rows.map((r) => <RequestRow key={r.id} r={r} />)}
            </section>
          )
        })}
      </main>
    </div>
  )
}

export function RequestRow({ r }: { r: RentalRequestSummary }) {
  const { t } = useLang()
  const worst = { ok: [t('检查都通过', 'All checks pass'), 'ok'], warn: [t('有要核对的', 'Some to check'), 'warn'], bad: [t('有不符合', 'Something fails'), 'bad'] }[r.worst] ?? ['', '']
  const level: Record<string, [string, string]> = {
    ok: [t('老租户 · 可靠', 'Returning · reliable'), 'ok'],
    warn: [t('老租户 · 有过小问题', 'Returning · minor issues'), 'warn'],
    bad: [t('老租户 · 有过严重问题', 'Returning · serious issues'), 'bad'],
    none: [t('老租户 · 还没记录', 'Returning · no records'), ''],
  }
  const lv = r.renterLevel ? level[r.renterLevel] : null
  return (
    <Link to={`/owner/requests/${r.id}`} className="card pad owner-car request-row">
      <div className="sum">
        <strong>{r.hirerName}</strong>
        <span className="tag">{r.statusText}</span>
      </div>
      <div className="meta">
        <span>{r.carName}</span>
        <span>{r.start} → {r.end}（{t(`${r.days} 天`, `${r.days} days`)}）</span>
        <span>${r.total.toLocaleString()} NZD</span>
        <span className="muted">{r.reference}</span>
      </div>
      <div className="meta">
        <span className={`tag ${worst[1]}`}>{worst[0]}</span>
        {lv && <span className={`tag ${lv[1]}`}>{lv[0]}</span>}
      </div>
    </Link>
  )
}
