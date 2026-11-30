import { useRef, useState, type ChangeEvent, type FormEvent } from 'react'
import type { Car } from '../types'
import { Link, Navigate, useNavigate, useParams } from 'react-router-dom'
import { PageHeader } from '../components/PageHeader'
import { useToast } from '../components/toast'
import { useCar } from '../lib/useCar'
import { Loading } from '../components/Loading'
import { newDraft, useIntentDrafts } from '../intentDrafts'
import { checkIntent, missingFields, quote } from '../lib/eligibility'
import { placeKey, placeLabel } from '../lib/places'
import { useLang } from '../i18n'
import type { IntentDraft, LicenceUpload } from '../types'
import { carsApi } from '../api/cars'
import { ageOn } from '../lib/dates'

type TextKey = { [K in keyof IntentDraft]: IntentDraft[K] extends string ? K : never }[keyof IntentDraft]
type BoolKey = { [K in keyof IntentDraft]: IntentDraft[K] extends boolean ? K : never }[keyof IntentDraft]

export function IntentPage() {
  const { car, error } = useCar(useParams().carId)
  if (error) return <Navigate to="/" replace />
  if (!car) return <Loading />
  return <IntentForm car={car} />
}

function IntentForm({ car }: { car: Car }) {
  const drafts = useIntentDrafts()
  const navigate = useNavigate()
  const toast = useToast()
  const { t, lang } = useLang()
  const [draft, setDraft] = useState<IntentDraft>(() => drafts.get(car.id) ?? newDraft(car))

  const update = (patch: Partial<IntentDraft>) => {
    const next = { ...draft, ...patch }
    setDraft(next)
    drafts.set(car.id, next)
  }
  // 点过发送后，没填的必填项、没勾的勾选项标红
  const [tried, setTried] = useState(false)
  const formRef = useRef<HTMLFormElement>(null)
  const missingKeys = new Set<string>(tried ? missingFields(draft, t).map((m) => m.key) : [])
  if (tried && !draft.selfDriveOnly) missingKeys.add('selfDriveOnly')
  if (tried && !draft.consent) missingKeys.add('consent')
  if (tried) for (const c of checkIntent(car, draft, t)) if (c.level === 'bad' && c.field) missingKeys.add(c.field)

  const text = (key: TextKey, label: string, type = 'text', full = false) => (
    <label className={`field ${full ? 'full' : ''} ${missingKeys.has(key) ? 'missing' : ''}`}>
      {label}
      <input name={key} type={type} value={draft[key]} onChange={(e) => update({ [key]: e.target.value })} />
    </label>
  )
  const check = (key: BoolKey, label: string) => (
    <label className={`check full ${missingKeys.has(key) ? 'missing' : ''}`}>
      <input type="checkbox" name={key} checked={draft[key]} onChange={(e) => update({ [key]: e.target.checked })} />
      {label}
    </label>
  )

  const q = quote(car, draft)
  const checks = checkIntent(car, draft, t)

  // 驾照文件：1–4 个（照片或 PDF；正反面可以在一张里；非英文驾照把 NZTA 认可的翻译一起传）
  const [files, setFiles] = useState<{ file: File; url: string }[]>([])
  const [reading, setReading] = useState(false)
  const [sending, setSending] = useState(false)

  const add = (e: ChangeEvent<HTMLInputElement>) => {
    const picked = [...(e.target.files ?? [])]
    e.target.value = ''
    setFiles((f) => [...f, ...picked.map((file) => ({ file, url: file.type === 'application/pdf' ? '' : URL.createObjectURL(file) }))].slice(0, 4))
  }
  const remove = (n: number) => setFiles((f) => { if (f[n].url) URL.revokeObjectURL(f[n].url); return f.filter((_, i) => i !== n) })

  // AI 读出的内容填进下面的表格，租户核对、改正
  const read = async () => {
    setReading(true)
    try {
      const result = await carsApi.uploadLicence(car.id, files.map((f) => f.file))
      update(fromLicence(draft, result))
      if (result.licence?.isLicence) toast(t('已读出驾照内容，请核对下面自动填好的项目', 'Licence read. Please check the details filled in below'))
    } catch (err) {
      toast(err instanceof Error ? err.message : String(err))
    } finally {
      setReading(false)
    }
  }

  /**
   * 页面滚到要处理的那几项里最靠上的一项（放在屏幕中间，不被底部按钮挡住），闪一下提示；
   * 文字输入框顺便把光标放进去。日期、勾选框不自动打开，免得手机上弹出选择器。
   */
  const goTo = (names: string[]) => {
    const form = formRef.current
    if (!form) return
    const found = names
      .map((n) => form.querySelector<HTMLElement>(`[name="${n}"]`) ?? document.getElementById(n))
      .filter((el): el is HTMLElement => el !== null)
    const first = found.sort((a, b) => (a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1))[0]
    if (!first) return
    const box = first.closest<HTMLElement>('label, fieldset, .flag') ?? first
    box.scrollIntoView({ behavior: 'smooth', block: 'center' })
    box.classList.remove('attention')
    void box.offsetWidth // 重新触发动画
    box.classList.add('attention')
    window.setTimeout(() => box.classList.remove('attention'), 1600)
    if (first instanceof HTMLInputElement && ['text', 'tel', 'email', 'number'].includes(first.type)) first.focus({ preventScroll: true })
    else if (first instanceof HTMLTextAreaElement) first.focus({ preventScroll: true })
  }

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setTried(true)
    if (!draft.requestId) {
      toast(t('请先拍驾照正面和背面', 'Please add photos of the front and back of your licence first'))
      goTo(['licence'])
      return
    }
    const missing = missingFields(draft, t)
    const bad = checks.filter((c) => c.level === 'bad')
    const unticked = [!draft.selfDriveOnly && 'selfDriveOnly', !draft.consent && 'consent'].filter((x): x is string => !!x)
    if (missing.length > 0 || bad.length > 0 || unticked.length > 0) {
      // 一次说清楚还差什么，再滚到最靠上的那一项
      const parts = [
        missing.length > 0 && t(`还没填：${missing.map((m) => m.label).join('、')}`, `Still missing: ${missing.map((m) => m.label).join(', ')}`),
        bad.length > 0 && t('有不符合的项目（红色提示）', 'Some items don\'t qualify (in red)'),
        unticked.length > 0 && t('还有勾选项没勾', 'Some boxes still need ticking'),
      ].filter(Boolean)
      toast(parts.join(t('；', '; ')))
      goTo([...missing.map((m) => m.key), ...bad.map((c) => c.field ?? 'checks'), ...unticked])
      return
    }
    setSending(true)
    try {
      const sent = await carsApi.submitRequest(car.id, draft)
      drafts.set(car.id, { ...draft, reference: sent.reference })
      // 合同页的链接带上申请 id 和凭据：以后再打开（刷新、换设备）也能从服务器取回
      navigate(`/cars/${car.id}/contract?r=${sent.id}&s=${draft.secret}`)
    } catch (err) {
      toast(err instanceof Error ? err.message : String(err))
    } finally {
      setSending(false)
    }
  }

  const lic = draft.licence

  return (
    <div className="page">
      <PageHeader title={t('租赁意向', 'Rental request')} sub={`${car.name} · ${t('车主', 'Owner')} ${car.owner.name}`} actions={<Link className="chip" to={`/cars/${car.id}`}>‹ {t('返回', 'Back')}</Link>} />
      <main>
        <form ref={formRef} onSubmit={submit} noValidate>
          {draft.reference && <div className="flag good">{t(`这份申请已经发给车主（编号 ${draft.reference}）。`, `This request was sent to the owner (reference ${draft.reference}).`)} <Link to={`/cars/${car.id}/contract?r=${draft.requestId}&s=${draft.secret}`}>{t('看合同', 'View the agreement')}</Link></div>}
          <fieldset id="licence">
            <legend>{t('驾照', 'Driver licence')}</legend>
            <p className="hint">{t(
              '上传主驾驶人驾照的正面和背面：可以分两张拍，也可以一张拍两面，或者传 PDF（最多 4 个文件，整张卡、不反光）。驾照不是英文的，把 NZTA 认可的英文翻译或国际驾照一起传。AI 会读出姓名、号码、日期，填进下面的表格，你核对一下就行。文件只发给这台车的车主。',
              'Upload the front and back of the main driver\'s licence: two photos, one photo showing both sides, or a PDF (up to 4 files; whole card, no glare). If the licence isn\'t in English, add the NZTA-approved translation or International Driving Permit. The AI reads the name, number and dates into the form below for you to check. The files go only to this car\'s owner.',
            )}</p>
            <div className="licence-shots">
              {files.map((f, n) => (
                <div key={n} className="licence-shot has">
                  {f.url ? <img src={f.url} alt="" /> : <span className="licence-pdf">PDF<small>{f.file.name}</small></span>}
                  {!draft.requestId && <button type="button" className="licence-remove" aria-label={t('移除', 'Remove')} onClick={() => remove(n)}>×</button>}
                </div>
              ))}
              {files.length < 4 && !draft.requestId && <>
                <label className="licence-shot">
                  <span className="licence-plus">+</span><span>{t('拍照', 'Take photo')}</span>
                  <input type="file" accept="image/*" capture="environment" hidden onChange={add} disabled={reading} />
                </label>
                <label className="licence-shot">
                  <span className="licence-plus">⇪</span><span>{t('选文件（照片 / PDF）', 'Choose files (photo / PDF)')}</span>
                  <input type="file" accept="image/*,application/pdf" multiple hidden onChange={add} disabled={reading} />
                </label>
              </>}
            </div>
            {!draft.requestId && files.length > 0 && <button type="button" className="btn" disabled={reading} onClick={read}>{reading ? t('正在读驾照，大约 10–20 秒…', 'Reading the licence, about 10–20 seconds…') : t('上传并识别', 'Upload and read')}</button>}
            {draft.requestId && !draft.reference && <button type="button" className="chip" onClick={() => { update({ requestId: '', secret: '', licence: null }); setFiles([]) }}>{t('重新上传驾照', 'Upload the licence again')}</button>}
            {lic && !reading && (
              lic.licence?.isLicence
                ? <div className={`flag ${lic.problems.length > 0 ? 'warn' : 'good'}`}>
                    {t(`已读出：${lic.licence.fullName ?? ''}，${lic.licence.country ?? ''}驾照，号码 ${lic.licence.number ?? '—'}`, `Read: ${lic.licence.fullName ?? ''}, ${lic.licence.country ?? ''} licence ${lic.licence.number ?? '—'}`)}
                    {lic.licence.translationIncluded && <div>{t(`已附英文翻译${lic.licence.translationRef ? `（${lic.licence.translationRef}）` : ''}，取车时带上原件和翻译。`, `English translation attached${lic.licence.translationRef ? ` (${lic.licence.translationRef})` : ''}; bring the original and the translation to pick-up.`)}</div>}
                    {!lic.licence.expiry && <div>{t('没读到到期日（长期有效的驾照没有），到期日一栏可以留空。', 'No expiry date found (long-term licences have none); you can leave the expiry blank.')}</div>}
                    {lic.problems.map((p) => <div key={p}>{p} {t('可以重拍。', 'You can retake it.')}</div>)}
                  </div>
                : <div className="flag warn">{lic.error ?? (lic.problems.length > 0 ? lic.problems.join(' ') : t('没读出驾照内容。', 'Couldn\'t read the licence.'))} {t('请照着驾照手动填写下面的项目，或重拍。', 'Fill in the details below from your licence, or retake the photos.')}</div>
            )}
          </fieldset>

          <fieldset>
            <legend>{t('时间和地点', 'When and where')}</legend>
            <div className="grid">
              {text('start', t('取车日期', 'Pick-up date'), 'date')}{text('startTime', t('取车时间', 'Pick-up time'), 'time')}
              {text('end', t('还车日期', 'Return date'), 'date')}{text('endTime', t('还车时间', 'Return time'), 'time')}
              <label className="field">{t('取车地点', 'Pick-up location')}
                <select value={draft.pickup} onChange={(e) => update({ pickup: e.target.value })}>
                  {car.pickups.map((p) => <option key={placeKey(p)} value={placeKey(p)}>{placeLabel(p, lang)}</option>)}
                </select>
              </label>
              <label className="field">{t('还车地点', 'Return location')}
                <select value={draft.return} onChange={(e) => update({ return: e.target.value })}>
                  {car.returns.map((p) => <option key={placeKey(p)} value={placeKey(p)}>{placeLabel(p, lang)}</option>)}
                </select>
              </label>
              <label className={`field ${missingKeys.has('passengers') ? 'missing' : ''}`}>{t('人数', 'People')}
                <input name="passengers" type="number" min={1} value={draft.passengers} onChange={(e) => update({ passengers: Number(e.target.value) })} />
              </label>
              <label className={`field full ${missingKeys.has('route') ? 'missing' : ''}`}>{t('路线概要', 'Route outline')} <small>{t('给车主看，不进合同', 'For the owner, not part of the contract')}</small>
                <textarea name="route" value={draft.route} placeholder={t('例如：基督城 → 特卡波 → 库克山 → 瓦纳卡 → 皇后镇', 'e.g. Christchurch → Tekapo → Mt Cook → Wānaka → Queenstown')} onChange={(e) => update({ route: e.target.value })} />
              </label>
            </div>
          </fieldset>

          <fieldset>
            <legend>{t('租客（Hirer）', 'Hirer')}</legend>
            <p className="hint">{t('合同是英文，以下信息请用英文或拼音填写。', 'The contract is in English. Please fill these in English.')}</p>
            <div className="grid">
              {text('hirerName', t('姓名（同证件）', 'Full name (as on ID)'), 'text', true)}
              {text('hirerAddress', t('常住地址（含国家）', 'Home address (incl. country)'), 'text', true)}
              {text('hirerNzAddress', t('新西兰临时地址（如有）', 'Address in NZ (if any)'), 'text', true)}
              {text('hirerPhone', t('电话', 'Phone'), 'tel')}{text('hirerEmail', t('邮箱', 'Email'), 'email')}
            </div>
          </fieldset>

          <fieldset>
            <legend>{t('主驾驶人', 'Main driver')}</legend>
            <div className="grid">
              {check('driverIsHirer', t('主驾驶人就是租客本人', 'The hirer is the main driver'))}
              {!draft.driverIsHirer && <>
                {text('driverName', t('主驾驶人姓名', 'Main driver name'), 'text', true)}
                {text('driverAddress', t('主驾驶人地址', 'Main driver address'), 'text', true)}
                {text('driverPhone', t('主驾驶人电话', 'Main driver phone'), 'tel')}
              </>}
              {text('dob', t('出生日期', 'Date of birth'), 'date')}{text('licenceNo', t('驾照号码', 'Licence number'))}
              {text('licenceExpiry', t('驾照到期日（长期有效的留空）', 'Licence expiry (blank if it doesn\'t expire)'), 'date')}{text('licenceCountry', t('签发国家 / 州', 'Issuing country / state'))}
              {text('licenceClass', t('驾照类别 / 限制', 'Licence class / conditions'))}{text('licenceYears', t('持照年数（选填）', 'Years licensed (optional)'), 'number')}
              {check('licenceNotEnglish', t('驾照不是英文', 'My licence is not in English'))}
              {draft.licenceNotEnglish && check('hasTranslation', t('我会带 NZTA 认可的英文翻译或国际驾照（IDP）', 'I will bring an NZTA-approved translation or an International Driving Permit'))}
              <label className="field full">{t('其他驾驶人姓名', 'Other drivers')} <small>{t('每位都要当面查驾照', 'Each licence is checked in person')}</small>
                <textarea value={draft.otherDrivers} onChange={(e) => update({ otherDrivers: e.target.value })} />
              </label>
            </div>
          </fieldset>

          <div className="card pad checks" id="checks">
            <div className="sum">
              <span>{t(`${q.days} 天`, `${q.days} days`)} × ${car.dailyRate}{q.oneWayFee ? t(` + 异地还车 $${q.oneWayFee}`, ` + one-way fee $${q.oneWayFee}`) : ''}</span>
              <b className="big">${q.total.toLocaleString()} NZD</b>
            </div>
            {checks.map((c) => <div key={c.text} className={`flag ${c.level}`}>{c.text}</div>)}
            <p className="hint">{t('费用当面支付，网站不收款。最终以车主确认为准。', 'You pay in person; this site takes no payments. The owner confirms the final price.')}</p>
          </div>

          {check('selfDriveOnly', t('只用于自驾旅行，不用于有偿载客、转租或比赛', 'Self-drive travel only: no paid passengers, sub-letting or racing'))}
          {check('consent', t(
            '同意把驾照照片和以上信息提供给车主，用于决定是否出租和办理合同；租车后车主会记录这次用车情况（是否按时还车、车况、付款等），记录在本网站的车主之间共享。',
            'I agree to share my licence photos and the details above with the owner to decide on and arrange the hire. After the hire the owner records how it went (on-time return, condition, payment), and these records are shared among the owners on this site.',
          ))}
          <div className="sticky-bar"><button className="btn" type="submit" disabled={sending || reading || !!draft.reference}>{sending ? t('发送中…', 'Sending…') : draft.reference ? t('已发送', 'Sent') : t('发送给车主并生成合同', 'Send to the owner and create the agreement')}</button></div>
        </form>
      </main>
    </div>
  )
}

// AI 读出的驾照内容填进表格（读不出的项不动）。主驾驶人就是租客时，姓名填到租客姓名（空着才填）。
function fromLicence(d: IntentDraft, r: LicenceUpload): Partial<IntentDraft> {
  const l = r.licence
  const patch: Partial<IntentDraft> = { requestId: r.id, secret: r.secret, licence: r }
  if (!l?.isLicence) return patch
  // 合同上写「名 姓」：AI 分出了姓和名就按这个顺序，否则用证件上的写法
  const name = titleCase(l.givenNames && l.surname ? `${l.givenNames} ${l.surname}` : l.fullName ?? '')
  if (name) {
    if (d.driverIsHirer) { if (!d.hirerName) patch.hirerName = name }
    else if (!d.driverName) patch.driverName = name
  }
  if (l.dob) patch.dob = l.dob
  if (l.number) patch.licenceNo = l.number
  if (l.expiry) patch.licenceExpiry = l.expiry
  if (l.country) patch.licenceCountry = [l.state, l.country].filter(Boolean).join(', ')
  if (l.classes.length > 0 || l.conditions) patch.licenceClass = [l.classes.join(' '), l.conditions].filter(Boolean).join('; ')
  if (l.firstIssued) patch.licenceYears = String(Math.max(0, ageOn(l.firstIssued, d.start)))
  patch.licenceNotEnglish = !l.english
  if (!l.english && l.translationIncluded) patch.hasTranslation = true
  return patch
}

function titleCase(s: string): string {
  return s.toLowerCase().replace(/(^|[\s'-])\p{L}/gu, (m) => m.toUpperCase())
}
