import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { requestsApi } from '../../api/owner'
import { Loading } from '../../components/Loading'
import { PageHeader } from '../../components/PageHeader'
import { useToast } from '../../components/toast'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import type { RentalRequest } from '../../types'
import { RecordForm, RenterBrief } from './renterParts'

// 车主：一份租车申请。AI 整理好的要点在最上面（检查清单、租户库里的记录），
// 下面是驾照照片和读出的内容（和租户填的对照）、行程，最后是接受 / 婉拒 / 交接 / 用车记录。
export function OwnerRequestPage() {
  const { requestId = '' } = useParams()
  const { t } = useLang()
  const toast = useToast()
  const { data: r, error, set } = useLoad(() => requestsApi.get(requestId), [requestId])
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)

  if (error) return <div className="page"><main><div className="flag bad">{error}</div></main></div>
  if (!r) return <Loading />
  const s = r.summary
  const i = r.intent
  const l = r.licence

  const act = async (run: () => Promise<RentalRequest>, done: string) => {
    setBusy(true)
    try {
      set(await run())
      toast(done)
    } catch (err) {
      toast(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy(false)
    }
  }
  const status = (st: string, done: string) => act(() => requestsApi.setStatus(r.summary.id, st, note || undefined), done)

  // 驾照照片读出的 vs 租户填的
  const driverName = i.driverIsHirer ? i.hirerName : i.driverName
  const rows: [string, string | null | undefined, string][] = [
    [t('姓名', 'Name'), [l?.fullName, l?.nativeName].filter(Boolean).join(' / '), driverName],
    [t('驾照号码', 'Licence number'), [l?.number, l?.cardVersion && t(`卡版本 ${l.cardVersion}`, `card version ${l.cardVersion}`)].filter(Boolean).join(' · '), i.licenceNo],
    [t('出生日期', 'Date of birth'), l?.dob, i.dob],
    [t('到期日', 'Expiry'), l?.expiry, i.licenceExpiry],
    [t('签发地', 'Issued in'), [l?.state, l?.country].filter(Boolean).join(', '), i.licenceCountry],
    [t('初次领证 / 签发日', 'First licensed / issued'), [l?.firstIssued, l?.issued].filter(Boolean).join(' / '), t(`填的持照 ${i.licenceYears} 年`, `${i.licenceYears} years given`)],
    [t('类别 / 条件', 'Classes / conditions'), [l?.classes.join(' '), l?.conditions].filter(Boolean).join('; '), i.licenceClass],
    [t('英文翻译', 'English translation'), l ? (l.translationIncluded ? t(`已附${l.translationRef ? `（${l.translationRef}）` : ''}`, `Attached${l.translationRef ? ` (${l.translationRef})` : ''}`) : t('没附', 'None')) : null, i.hasTranslation ? t('会带', 'Will bring') : '—'],
    [t('英文驾照', 'In English'), l ? (l.english ? t('是', 'Yes') : t('不是', 'No')) : null, i.licenceNotEnglish ? (i.hasTranslation ? t('不是，会带翻译 / IDP', 'No; will bring translation / IDP') : t('不是', 'No')) : t('是', 'Yes')],
  ]

  return (
    <div className="page">
      <PageHeader title={`${i.hirerName} · ${s.carName}`} sub={`${s.reference} · ${s.statusText} · ${s.submittedAt ? new Date(s.submittedAt).toLocaleString() : ''}`}
        actions={<Link className="chip" to="/owner/requests">‹ {t('租车申请', 'Requests')}</Link>} />
      <main>
        <section className="card pad">
          <h2>{t('要点', 'Summary')} <span className="tag">{t('AI 整理', 'AI summary')}</span></h2>
          <div className="sum">
            <span>{i.start} {i.startTime} → {i.end} {i.endTime} · {t(`${s.days} 天`, `${s.days} days`)} · {t(`${i.passengers} 人`, `${i.passengers} people`)}</span>
            <b className="big">${s.total.toLocaleString()} NZD</b>
          </div>
          {r.renter ? <RenterBrief renter={r.renter} /> : <div className="flag">{t('新租户：租户库里没有这张驾照的记录。', 'New renter: this licence isn\'t in the renter database.')}</div>}
          {r.renterMatchNote && <div className="flag warn">{r.renterMatchNote}</div>}
          {r.renter && <Link className="chip" to={`/owner/renters/${r.renter.id}`}>{t('看这位租户的全部记录', 'See all records for this renter')} ›</Link>}
          {r.possibleRenters.map((h) => (
            <div key={h.renter.id} className="possible-renter">
              <div className="flag warn">{h.text}</div>
              <RenterBrief renter={h.renter} />
              <Link className="chip" to={`/owner/renters/${h.renter.id}`}>{t('看这位租户', 'See this renter')} ›</Link>
            </div>
          ))}
          {r.checks.map((c) => <div key={c.code} className={`flag ${c.level === 'ok' ? 'good' : c.level}`}>{c.text}</div>)}
        </section>

        <Link className="btn ghost full-btn" to={`/owner/requests/${s.id}/contract`}>{t('合同（预填好，下载 PDF 打印后当面签字）', 'Agreement (pre-filled; download the PDF, print and sign in person)')}</Link>

        <section className="card pad">
          <h2>{t('驾照', 'Licence')}</h2>
          <div className="licence-shots">
            {r.licenceFiles.map((f, n) => (
              <a key={f.url} className="licence-shot has" href={f.url} target="_blank" rel="noreferrer">
                {f.pdf ? <span className="licence-pdf">PDF<small>{t('点开查看', 'Tap to open')}</small></span> : <img src={f.url} alt="" />}
                <span>{t(`文件 ${n + 1}`, `File ${n + 1}`)}</span>
              </a>
            ))}
          </div>
          {r.licenceError && <div className="flag warn">{r.licenceError}</div>}
          {r.licenceProblems.map((p) => <div key={p} className="flag warn">{p}</div>)}
          <div className="licence-compare">
            <div className="compare-head"><span /><span>{t('照片读出', 'From the photo')}</span><span>{t('租户填的', 'Renter entered')}</span></div>
            {rows.map(([k, photo, form]) => (
              <div key={k} className="compare-row"><span>{k}</span><span>{photo || '—'}</span><span>{form || '—'}</span></div>
            ))}
          </div>
          {l?.datesAsWritten && <p className="hint">{t('证件上日期的原样写法：', 'Dates as printed: ')}{l.datesAsWritten}</p>}
          <p className="hint">{t('AI 只读证件上的字，不判断真伪。取车时请当面核对驾照原件（和翻译 / IDP）。', 'The AI only reads what is printed and does not check whether the card is genuine. Check the original licence (and translation / IDP) in person at pick-up.')}</p>
        </section>

        <section className="card pad">
          <h2>{t('租客和行程', 'Hirer and trip')}</h2>
          <div className="ins-row"><span>{t('租客', 'Hirer')}</span><span>{i.hirerName}</span></div>
          <div className="ins-row"><span>{t('电话 / 邮箱', 'Phone / email')}</span><span><a href={`tel:${i.hirerPhone}`}>{i.hirerPhone}</a> · <a href={`mailto:${i.hirerEmail}`}>{i.hirerEmail}</a></span></div>
          <div className="ins-row"><span>{t('常住地址', 'Home address')}</span><span>{i.hirerAddress}</span></div>
          {i.hirerNzAddress && <div className="ins-row"><span>{t('新西兰地址', 'NZ address')}</span><span>{i.hirerNzAddress}</span></div>}
          {!i.driverIsHirer && <div className="ins-row"><span>{t('主驾驶人', 'Main driver')}</span><span>{i.driverName} · {i.driverPhone} · {i.driverAddress}</span></div>}
          {i.otherDrivers && <div className="ins-row"><span>{t('其他驾驶人', 'Other drivers')}</span><span>{i.otherDrivers}</span></div>}
          <div className="ins-row"><span>{t('取车 / 还车', 'Pick-up / return')}</span><span>{i.pickup} → {i.return}</span></div>
          <div className="ins-row"><span>{t('路线', 'Route')}</span><span>{i.route || '—'}</span></div>
        </section>

        {(['new', 'accepted', 'declined', 'cancelled'].includes(s.status) || r.ownerNote) && <section className="card pad">
          <h2>{t('处理', 'Decision')}</h2>
          {r.ownerNote && <p className="hint">{t('备注：', 'Note: ')}{r.ownerNote}</p>}
          {['new', 'accepted', 'declined', 'cancelled'].includes(s.status) && (
            <label className="field full">{t('备注（只有你看得到）', 'Note (only you see this)')}<textarea value={note} onChange={(e) => setNote(e.target.value)} /></label>
          )}
          <div className="bar">
            {s.status === 'new' && <>
              <button className="btn" disabled={busy} onClick={() => status('accepted', t('已接受，这位租户已加入租户库', 'Accepted; the renter is now in the renter database'))}>{t('接受', 'Accept')}</button>
              <button className="btn ghost" disabled={busy} onClick={() => status('declined', t('已婉拒', 'Declined'))}>{t('婉拒', 'Decline')}</button>
            </>}
            {s.status === 'accepted' && <>
              {r.handoverId
                ? <Link className="btn" to={`/owner/cars/${s.carId}/handovers`}>{t('打开交接拍照', 'Open the handover photos')}</Link>
                : <button className="btn" disabled={busy} onClick={() => act(() => requestsApi.startHandover(s.id), t('已建好交接，取车时把链接给租户拍照', 'Handover created; give the renter the link at pick-up'))}>{t('开始交接拍照', 'Start handover photos')}</button>}
              <button className="btn ghost" disabled={busy} onClick={() => status('no_show', t('已记为没来取车', 'Recorded as a no-show'))}>{t('没来取车', 'No-show')}</button>
              <button className="btn ghost" disabled={busy} onClick={() => status('cancelled', t('已取消', 'Cancelled'))}>{t('取消', 'Cancel')}</button>
            </>}
            {['declined', 'cancelled'].includes(s.status) && <button className="btn ghost" disabled={busy} onClick={() => status('accepted', t('已接受', 'Accepted'))}>{t('改为接受', 'Accept after all')}</button>}
          </div>
        </section>}

        {r.renter && r.renterLinked && ['accepted', 'completed'].includes(s.status) && (
          <section className="card pad">
            <h2>{t('用车记录', 'Rental record')}</h2>
            {r.recorded
              ? <p className="hint">{t('这次租车已经记过了，可以在租户页查看。', 'This rental has a record; see the renter page.')} <Link to={`/owner/renters/${r.renter.id}`}>{t('打开', 'Open')}</Link></p>
              : <>
                  <p className="hint">{t('还车后填写：保存后申请标为已完成。记录在本网站的车主之间共享，帮大家判断租户是否可靠。', 'Fill in after the car is back: the request is then marked completed. Records are shared among owners on this site to judge reliability.')}</p>
                  <RecordForm fixedCarId={s.carId} requestId={s.id} onSubmit={async (body) => {
                    await requestsApi.addRecord(r.renter!.id, body)
                    set(await requestsApi.get(s.id))
                    toast(t('已保存用车记录', 'Rental record saved'))
                  }} />
                </>}
          </section>
        )}
      </main>
    </div>
  )
}
