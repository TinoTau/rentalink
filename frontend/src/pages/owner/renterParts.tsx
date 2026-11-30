import { useState, type FormEvent } from 'react'
import { useLang } from '../../i18n'
import type { NewRenterRecord, RenterRecord, RenterSummary } from '../../types'

// 租户库共用的小部件：可靠程度标签、用车记录表单、一条记录的展示。

export const levelClass: Record<string, string> = { ok: 'good', warn: 'warn', bad: 'bad', none: '' }

export function LevelTag({ level, text }: { level: string; text: string }) {
  return <span className={`tag level-${level}`}>{text}</span>
}

/** 租户库里的这个人：可靠程度、原因（租过几次、平均分、出过什么问题）。 */
export function RenterBrief({ renter }: { renter: RenterSummary }) {
  const { t } = useLang()
  return (
    <div className={`flag ${levelClass[renter.level] ?? ''}`}>
      <b>{renter.fullName}</b> · {renter.licenceCountry} {renter.licenceNumber} · <LevelTag level={renter.level} text={renter.levelText} />
      <div>{renter.reasons.length > 0 ? renter.reasons.join(t('；', '; ')) : t('租户库里有这个人，还没有用车记录。', 'In the renter database, no records yet.')}</div>
    </div>
  )
}

type Choice<T> = [T, string]

/** 车主填一次用车记录。carId 固定（从申请页）或可选（从租户页，选自己的车）。 */
export function RecordForm({ cars, fixedCarId, requestId, onSubmit }: {
  cars?: { id: string; name: string }[]
  fixedCarId?: string
  requestId?: string
  onSubmit: (body: NewRenterRecord) => Promise<void>
}) {
  const { t } = useLang()
  const [kind, setKind] = useState<'rental' | 'note'>('rental')
  const [carId, setCarId] = useState(fixedCarId ?? cars?.[0]?.id ?? '')
  const [onTime, setOnTime] = useState(true)
  const [damage, setDamage] = useState('none')
  const [fuelOk, setFuelOk] = useState(true)
  const [cleanOk, setCleanOk] = useState(true)
  const [payment, setPayment] = useState('ok')
  const [fines, setFines] = useState('none')
  const [rating, setRating] = useState(5)
  const [note, setNote] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')

  const yesNo = (value: boolean, set: (v: boolean) => void, yes: string, no: string) => (
    <div className="seg">
      <button type="button" className={`chip ${value ? 'on' : ''}`} onClick={() => set(true)}>{yes}</button>
      <button type="button" className={`chip ${!value ? 'on' : ''}`} onClick={() => set(false)}>{no}</button>
    </div>
  )
  const pick = <T extends string>(value: T, set: (v: T) => void, choices: Choice<T>[]) => (
    <div className="seg">{choices.map(([v, label]) => <button key={v} type="button" className={`chip ${value === v ? 'on' : ''}`} onClick={() => set(v)}>{label}</button>)}</div>
  )

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError('')
    try {
      await onSubmit(kind === 'rental'
        ? { kind, carId, requestId, onTime, damage, fuelOk, cleanOk, payment, fines, rating, note }
        : { kind, carId, requestId, note })
      setNote('')
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy(false)
    }
  }

  return (
    <form className="record-form" onSubmit={submit}>
      {!requestId && pick(kind, setKind, [['rental', t('一次用车', 'A rental')], ['note', t('只写备注', 'Just a note')]])}
      {!fixedCarId && cars && (
        <label className="field">{t('车辆', 'Car')}
          <select value={carId} onChange={(e) => setCarId(e.target.value)}>{cars.map((c) => <option key={c.id} value={c.id}>{c.name || c.id}</option>)}</select>
        </label>
      )}
      {kind === 'rental' && (
        <div className="record-grid">
          <span>{t('还车时间', 'Return time')}</span>{yesNo(onTime, setOnTime, t('按时', 'On time'), t('晚还', 'Late'))}
          <span>{t('车况', 'Condition')}</span>{pick(damage, setDamage, [['none', t('无损坏', 'No damage')], ['minor', t('轻微损坏', 'Minor damage')], ['major', t('严重损坏', 'Major damage')]])}
          <span>{t('油量', 'Fuel')}</span>{yesNo(fuelOk, setFuelOk, t('加够了', 'Full enough'), t('没加够', 'Short'))}
          <span>{t('清洁', 'Cleanliness')}</span>{yesNo(cleanOk, setCleanOk, t('干净', 'Clean'), t('不干净', 'Dirty'))}
          <span>{t('付款', 'Payment')}</span>{pick(payment, setPayment, [['ok', t('按时付清', 'Paid')], ['late', t('拖延', 'Late')], ['unpaid', t('欠款', 'Unpaid')]])}
          <span>{t('罚单 / 过路费', 'Fines / tolls')}</span>{pick(fines, setFines, [['none', t('没有', 'None')], ['paid', t('有，已付', 'Paid')], ['unpaid', t('有，没付', 'Unpaid')]])}
          <span>{t('评分', 'Rating')}</span>
          <div className="seg stars">{[1, 2, 3, 4, 5].map((n) => <button key={n} type="button" className={`chip ${rating >= n ? 'on' : ''}`} onClick={() => setRating(n)} aria-label={`${n}`}>★</button>)}</div>
        </div>
      )}
      <label className="field full">{t('备注', 'Note')} <small>{t('其他车主也看得到，请只写事实', 'Other owners can see this; stick to facts')}</small>
        <textarea value={note} maxLength={1000} onChange={(e) => setNote(e.target.value)} />
      </label>
      {error && <div className="flag bad">{error}</div>}
      <button className="btn" type="submit" disabled={busy || !carId}>{busy ? t('保存中…', 'Saving…') : t('保存记录', 'Save record')}</button>
    </form>
  )
}

/** 一条用车记录。 */
export function RecordRow({ r, onDelete }: { r: RenterRecord; onDelete?: () => void }) {
  const { t } = useLang()
  const bits: [string, string][] = []
  const flagBit = (cond: boolean | null | undefined, bad: string, cls = 'warn') => { if (cond) bits.push([bad, cls]) }
  if (r.kind === 'rental') {
    flagBit(r.onTime === false, t('晚还车', 'Late return'))
    flagBit(r.damage === 'minor', t('轻微损坏', 'Minor damage'))
    flagBit(r.damage === 'major', t('严重损坏', 'Major damage'), 'bad')
    flagBit(r.fuelOk === false, t('油没加够', 'Fuel short'))
    flagBit(r.cleanOk === false, t('不干净', 'Dirty'))
    flagBit(r.payment === 'late', t('付款拖延', 'Paid late'))
    flagBit(r.payment === 'unpaid', t('欠款', 'Unpaid'), 'bad')
    flagBit(r.fines === 'unpaid', t('罚单没付', 'Unpaid fines'), 'bad')
    flagBit(r.fines === 'paid', t('有罚单（已付）', 'Fines (paid)'), '')
  }
  const title = r.kind === 'no_show' ? t('没来取车', 'No-show') : r.kind === 'note' ? t('备注', 'Note') : t('用车', 'Rental')
  return (
    <div className="record-row">
      <div className="sum">
        <span><b>{title}</b> · {r.carName} · {new Date(r.createdAt).toLocaleDateString()}{r.requestReference ? ` · ${r.requestReference}` : ''}</span>
        <span className="muted">{t('记录人', 'By')} {r.ownerName}{r.mine && onDelete && <> · <button className="link" type="button" onClick={onDelete}>{t('删除', 'Delete')}</button></>}</span>
      </div>
      {r.kind === 'rental' && (
        <div className="record-tags">
          {r.rating != null && <span className="tag">{'★'.repeat(r.rating)}{'☆'.repeat(5 - r.rating)}</span>}
          {bits.length === 0 ? <span className="tag ok">{t('没有问题', 'No issues')}</span> : bits.map(([text, cls]) => <span key={text} className={`tag ${cls}`}>{text}</span>)}
        </div>
      )}
      {r.note && <p className="record-note">{r.note}</p>}
    </div>
  )
}
