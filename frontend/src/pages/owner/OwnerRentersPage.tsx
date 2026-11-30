import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { ownerApi, requestsApi } from '../../api/owner'
import { Loading } from '../../components/Loading'
import { PageHeader } from '../../components/PageHeader'
import { useToast } from '../../components/toast'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import { LevelTag, RecordForm, RecordRow, levelClass } from './renterParts'

// 租户库：本网站车主共享。接受租车申请时按驾照号码建立；每次还车后车主记一次用车情况，汇总出是否可靠。
export function OwnerRentersPage() {
  const { t } = useLang()
  const { data, error } = useLoad(requestsApi.renters, [])
  const [q, setQ] = useState('')
  const rows = (data ?? []).filter((r) => `${r.fullName} ${r.licenceNumber}`.toLowerCase().includes(q.trim().toLowerCase()))
  return (
    <div className="page">
      <PageHeader title={t('租户库', 'Renters')} sub={t('本网站的车主共享：用车记录、是否可靠', 'Shared among the owners on this site: rental records and reliability')}
        actions={<><Link className="chip" to="/owner/requests">{t('租车申请', 'Requests')}</Link><Link className="chip" to="/owner">‹ {t('我的车', 'My cars')}</Link></>} />
      <main>
        {error && <div className="flag bad">{error}</div>}
        <input className="search" placeholder={t('按姓名或驾照号码找', 'Search by name or licence number')} value={q} onChange={(e) => setQ(e.target.value)} />
        {!data ? <Loading /> : rows.length === 0 ? <p className="hint">{data.length === 0 ? t('还没有租户。接受租车申请时会自动加进来。', 'No renters yet. They are added when you accept a request.') : t('没找到。', 'No match.')}</p> : rows.map((r) => (
          <Link key={r.id} to={`/owner/renters/${r.id}`} className="card pad owner-car">
            <div className="sum"><strong>{r.fullName}</strong><LevelTag level={r.level} text={r.levelText} /></div>
            <div className="meta"><span>{r.licenceCountry} {r.licenceNumber}</span>{r.lastRecordAt && <span>{t('最近记录', 'Last record')} {new Date(r.lastRecordAt).toLocaleDateString()}</span>}</div>
            {r.reasons.length > 0 && <div className="meta"><span>{r.reasons.join(t('；', '; '))}</span></div>}
          </Link>
        ))}
      </main>
    </div>
  )
}

export function OwnerRenterPage() {
  const { renterId = '' } = useParams()
  const { t } = useLang()
  const toast = useToast()
  const { data: r, error, set } = useLoad(() => requestsApi.renter(renterId), [renterId])
  const { data: cars } = useLoad(ownerApi.cars, [])
  if (error) return <div className="page"><main><div className="flag bad">{error}</div></main></div>
  if (!r) return <Loading />
  const s = r.summary
  return (
    <div className="page">
      <PageHeader title={s.fullName} sub={`${s.licenceCountry} ${s.licenceNumber}`} actions={<Link className="chip" to="/owner/renters">‹ {t('租户库', 'Renters')}</Link>} />
      <main>
        <section className="card pad">
          <h2>{t('是否可靠', 'Reliability')} <LevelTag level={s.level} text={s.levelText} /></h2>
          <div className={`flag ${levelClass[s.level] ?? ''}`}>{s.reasons.length > 0 ? s.reasons.join(t('；', '; ')) : t('还没有用车记录。', 'No records yet.')}</div>
          <p className="hint">{t(
            '按本网站所有车主的记录汇总：没来取车、严重损坏、欠款、罚单没付或平均 2 分及以下为「注意」；晚还、轻微损坏、油不够、不干净、付款拖延或平均低于 4 分为「一般」。',
            'From all owners\' records on this site: a no-show, major damage, unpaid money or fines, or an average of 2 or less means "caution"; late return, minor damage, fuel short, dirty, late payment or an average under 4 means "minor issues".',
          )}</p>
        </section>

        <section className="card pad">
          <h2>{t('资料', 'Details')}</h2>
          <div className="ins-row"><span>{t('出生日期', 'Date of birth')}</span><span>{r.dob ?? '—'}</span></div>
          <div className="ins-row"><span>{t('用过的驾照', 'Licences used')}</span><span>{r.licences.map((l) => <span key={l.country + l.number} className="block">{l.country} {l.number}{l.expiry ? t(`，${l.expiry} 到期`, `, expires ${l.expiry}`) : t('，长期', ', no expiry')}</span>)}</span></div>
          <div className="ins-row"><span>{t('电话 / 邮箱', 'Phone / email')}</span><span>{r.phone} · {r.email}</span></div>
          <div className="ins-row"><span>{t('地址', 'Address')}</span><span>{r.address}</span></div>
        </section>

        <section className="card pad">
          <h2>{t('用车记录', 'Records')}</h2>
          {r.records.length === 0 && <p className="hint">{t('还没有记录。', 'No records yet.')}</p>}
          {r.records.map((x) => <RecordRow key={x.id} r={x} onDelete={async () => {
            if (!window.confirm(t('删除这条记录？', 'Delete this record?'))) return
            set(await requestsApi.deleteRecord(r.summary.id, x.id))
          }} />)}
        </section>

        {r.requests.length > 0 && (
          <section className="card pad">
            <h2>{t('租车申请', 'Requests')}</h2>
            {r.requests.map((q) => (
              <div key={q.id} className="ins-row">
                <span>{q.mine ? <Link to={`/owner/requests/${q.id}`}>{q.reference}</Link> : q.reference} · {q.carName}</span>
                <span>{q.start} → {q.end} · {q.statusText}</span>
              </div>
            ))}
          </section>
        )}

        {cars && cars.length > 0 && (
          <section className="card pad">
            <h2>{t('添加记录', 'Add a record')}</h2>
            <p className="hint">{t('只能给自己的车记。从租车申请页填会自动关联那次租车。', 'Only for your own cars. Filling it in from the request page links it to that rental.')}</p>
            <RecordForm cars={cars.map((c) => ({ id: c.id, name: c.name }))} onSubmit={async (body) => {
              set(await requestsApi.addRecord(r.summary.id, body))
              toast(t('已保存', 'Saved'))
            }} />
          </section>
        )}
      </main>
    </div>
  )
}
