import { useState, type FormEvent } from 'react'
import { Link, Navigate, useNavigate, useParams } from 'react-router-dom'
import { PageHeader } from '../components/PageHeader'
import { useToast } from '../components/toast'
import { findCar, ownerOf } from '../data/sampleCars'
import { newDraft, useIntentDrafts } from '../intentDrafts'
import { checkIntent, missingFields, quote } from '../lib/eligibility'
import { placeLabel } from '../lib/places'
import type { IntentDraft } from '../types'

type TextKey = { [K in keyof IntentDraft]: IntentDraft[K] extends string ? K : never }[keyof IntentDraft]
type BoolKey = { [K in keyof IntentDraft]: IntentDraft[K] extends boolean ? K : never }[keyof IntentDraft]

export function IntentPage() {
  const car = findCar(useParams().carId)
  const drafts = useIntentDrafts()
  const navigate = useNavigate()
  const toast = useToast()
  const [draft, setDraft] = useState<IntentDraft | null>(() => (car ? drafts.get(car.id) ?? newDraft(car) : null))
  if (!car || !draft) return <Navigate to="/" replace />

  const update = (patch: Partial<IntentDraft>) => {
    const next = { ...draft, ...patch }
    setDraft(next)
    drafts.set(car.id, next)
  }
  const text = (key: TextKey, label: string, type = 'text', full = false) => (
    <label className={`field ${full ? 'full' : ''}`}>
      {label}
      <input name={key} type={type} value={draft[key]} onChange={(e) => update({ [key]: e.target.value })} />
    </label>
  )
  const check = (key: BoolKey, label: string) => (
    <label className="check full">
      <input type="checkbox" name={key} checked={draft[key]} onChange={(e) => update({ [key]: e.target.checked })} />
      {label}
    </label>
  )

  const q = quote(car, draft)
  const checks = checkIntent(car, draft)

  const submit = (e: FormEvent) => {
    e.preventDefault()
    const missing = missingFields(draft)
    if (missing.length > 0) {
      toast(`还没填：${missing.map((m) => m.label).join('、')}`)
      document.querySelector<HTMLInputElement>(`[name=${missing[0].key}]`)?.focus()
      return
    }
    if (checks.some((c) => c.level === 'bad')) return toast('有不符合的项目，先处理红色提示')
    if (!draft.selfDriveOnly) return toast('请勾选只用于自驾')
    navigate(`/cars/${car.id}/contract`)
  }

  return (
    <div className="page">
      <PageHeader title="租赁意向" sub={`${car.name} · 车主 ${ownerOf(car).name}`} actions={<Link className="chip" to={`/cars/${car.id}`}>‹ 返回</Link>} />
      <main>
        <form onSubmit={submit} noValidate>
          <fieldset>
            <legend>时间和地点</legend>
            <div className="grid">
              {text('start', '取车日期', 'date')}{text('startTime', '取车时间', 'time')}
              {text('end', '还车日期', 'date')}{text('endTime', '还车时间', 'time')}
              <label className="field">取车地点
                <select value={draft.pickup} onChange={(e) => update({ pickup: e.target.value })}>
                  {car.pickups.map((p) => <option key={placeLabel(p)}>{placeLabel(p)}</option>)}
                </select>
              </label>
              <label className="field">还车地点
                <select value={draft.return} onChange={(e) => update({ return: e.target.value })}>
                  {car.returns.map((p) => <option key={placeLabel(p)}>{placeLabel(p)}</option>)}
                </select>
              </label>
              <label className="field">人数
                <input type="number" min={1} value={draft.passengers} onChange={(e) => update({ passengers: Number(e.target.value) })} />
              </label>
              <label className="field full">路线概要 <small>给车主看，不进合同</small>
                <textarea value={draft.route} placeholder="例如：基督城 → 特卡波 → 库克山 → 瓦纳卡 → 皇后镇" onChange={(e) => update({ route: e.target.value })} />
              </label>
            </div>
          </fieldset>

          <fieldset>
            <legend>租客（Hirer）</legend>
            <p className="hint">合同是英文，以下信息请用英文或拼音填写。</p>
            <div className="grid">
              {text('hirerName', '姓名（同证件）', 'text', true)}
              {text('hirerAddress', '常住地址（含国家）', 'text', true)}
              {text('hirerNzAddress', '新西兰临时地址（如有）', 'text', true)}
              {text('hirerPhone', '电话', 'tel')}{text('hirerEmail', '邮箱', 'email')}
            </div>
          </fieldset>

          <fieldset>
            <legend>主驾驶人</legend>
            <div className="grid">
              {check('driverIsHirer', '主驾驶人就是租客本人')}
              {!draft.driverIsHirer && <>
                {text('driverName', '主驾驶人姓名', 'text', true)}
                {text('driverAddress', '主驾驶人地址', 'text', true)}
                {text('driverPhone', '主驾驶人电话', 'tel')}
              </>}
              {text('dob', '出生日期', 'date')}{text('licenceNo', '驾照号码')}
              {text('licenceExpiry', '驾照到期日', 'date')}{text('licenceCountry', '签发国家 / 州')}
              {text('licenceClass', '驾照类别 / 限制')}{text('licenceYears', '持照年数', 'number')}
              {check('licenceNotEnglish', '驾照不是英文')}
              {draft.licenceNotEnglish && check('hasTranslation', '我会带 NZTA 认可的英文翻译或国际驾照（IDP）')}
              <label className="field full">其他驾驶人姓名 <small>每位都要当面查驾照</small>
                <textarea value={draft.otherDrivers} onChange={(e) => update({ otherDrivers: e.target.value })} />
              </label>
            </div>
          </fieldset>

          <div className="card pad checks">
            <div className="sum">
              <span>{q.days} 天 × ${car.dailyRate}{q.oneWayFee ? ` + 异地还车 $${q.oneWayFee}` : ''}</span>
              <b className="big">${q.total.toLocaleString()} NZD</b>
            </div>
            {checks.map((c) => <div key={c.text} className={`flag ${c.level}`}>{c.text}</div>)}
            <p className="hint">费用当面支付，网站不收款。最终以车主确认为准。</p>
          </div>

          {check('selfDriveOnly', '只用于自驾旅行，不用于有偿载客、转租或比赛')}
          <div className="sticky-bar"><button className="btn" type="submit">生成合同</button></div>
        </form>
      </main>
    </div>
  )
}
