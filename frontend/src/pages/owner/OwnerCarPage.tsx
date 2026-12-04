import { lazy, Suspense, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { ownerApi } from '../../api/owner'
import type { CarInputDto } from '../../api/generated'
import { DocumentCard } from '../../components/DocumentCard'
import { Loading } from '../../components/Loading'
import { PhotoGallery } from '../../components/PhotoGallery'
import { SpinViewer } from '../../components/SpinViewer'
import { PageHeader } from '../../components/PageHeader'
import { useToast } from '../../components/toast'
import { termOptions, useLang, useTerm } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import type { OwnerCar, Place } from '../../types'
import { flagOf } from './OwnerHomePage'

// 车内漫游用 three.js，体积大，用到时再加载
const WalkViewer = lazy(() => import('../../components/WalkViewer').then((m) => ({ default: m.WalkViewer })))

// 一辆车的登记：先按顺序拍资料（AI 识别 → 核对确认），再拍外观、车内全景，最后填价格规则并上架。
export function OwnerCarPage() {
  const carId = useParams().carId ?? ''
  const { t } = useLang()
  const { data, error, reload } = useLoad(() => ownerApi.car(carId), [carId])
  const guide = useLoad(ownerApi.guide, [])
  // TSL 是车主本人的证书（每个车主一份），也放在这里，免得到处找
  const ownerDocs = useLoad(ownerApi.ownerDocuments, [])

  if (error) return <div className="page"><main><div className="flag bad">{error}</div><Link className="chip" to="/owner">‹ {t('返回', 'Back')}</Link></main></div>
  if (!data || !guide.data) return <Loading />
  const car = data.car
  const photosDone = data.listingPhotos.filter((p) => p.verdict !== 'retake').length
  const exteriorCount = guide.data.angles.filter((a) => a.key !== 'dashboard').length
  const status = data.visible ? t('租户可见', 'Visible to renters') : data.listed ? t('资料不全，租户看不到', 'Hidden: documents incomplete') : t('未上架', 'Not listed')

  return (
    <div className="page">
      <PageHeader
        title={car.name || car.id}
        sub={`${car.plate || t('车牌未登记', 'No plate yet')} · ${status}`}
        actions={<><Link className="chip" to="/owner">‹ {t('我的车', 'My cars')}</Link>{data.visible && <Link className="chip" to={`/cars/${car.id}`}>{t('租户看到的页面', 'Renter view')}</Link>}</>}
      />
      <main>
        {!guide.data.aiEnabled && <div className="flag warn">{t('还没有配置 AI 密钥：资料需要手动填写，照片不做检查。', 'No AI key is set: fill in documents by hand; photos aren\'t checked.')}</div>}
        <section className="card pad">
          <h2>{t('上架检查', 'Listing check')}</h2>
          {data.compliance.map((i) => (
            <div key={i.key} className={`flag ${flagOf(i)}`}>{i.label}: {i.detail}</div>
          ))}
          <p className="hint">{t(
            '有一项过期或缺少，车辆就不会出现在租户列表里。TSL 证书是你本人的，所有车共用一份，在下面第 1 步或「我的资料」里上传。',
            'If anything is expired or missing, the car won\'t appear to renters. The TSL certificate is yours and covers all your cars; upload it in step 1 below or under "My details".',
          )}</p>
        </section>

        <h2 className="section-title">{t('1. 拍资料（AI 识别后核对）', '1. Documents (AI reads them, you check)')}</h2>
        {ownerDocs.data && guide.data.documents.filter((k) => k.scope === 'owner').map((k) => (
          <DocumentCard
            key={`${k.key}-${ownerDocs.data!.find((d) => d.kind === k.key)?.id ?? 'none'}`}
            kind={k}
            document={ownerDocs.data!.find((d) => d.kind === k.key)}
            compliance={data.compliance.find((c) => c.key === k.key)}
            onChanged={() => { ownerDocs.reload(); reload() }}
          />
        ))}
        {guide.data.documents.filter((k) => k.scope === 'car').map((k) => (
          <DocumentCard
            key={`${k.key}-${data.documents.find((d) => d.kind === k.key)?.id ?? 'none'}`}
            kind={k}
            carId={car.id}
            document={data.documents.find((d) => d.kind === k.key)}
            compliance={data.compliance.find((c) => c.key === k.key)}
            onChanged={reload}
          />
        ))}

        <h2 className="section-title">{t('2. 外观和车内', '2. Outside and inside')}</h2>
        <section className="card pad owner-media">
          <div className="sum"><strong>{t('外观照片（引导拍照）', 'Exterior photos (guided)')}</strong><span className={`tag ${photosDone === exteriorCount ? 'ok' : ''}`}>{photosDone} / {exteriorCount}</span></div>
          <p className="hint">{t('按 8 个角度依次拍，取景框有车辆轮廓，AI 检查拍得对不对。下面是租户看到的样子，左右拖动切换。', 'Eight angles in turn with a car outline in the frame; the AI checks each shot. Below is what renters see; drag left or right.')}</p>
          <PhotoGallery car={car} empty={<p className="hint">{t('还没有外观照片。', 'No exterior photos yet.')}</p>} />
          <Link className="btn ghost" to={`/owner/cars/${car.id}/photos`}>{car.photos.length > 0 ? t('重拍或补拍外观照片', 'Reshoot exterior photos') : t('开始拍外观照片', 'Shoot exterior photos')}</Link>
        </section>
        <section className="card pad owner-media">
          <div className="sum"><strong>{t('车外 360°', 'Exterior 360°')}</strong><span className={`tag ${car.spin ? 'ok' : ''}`}>{car.spin ? t('已生成', 'Ready') : t('未拍', 'Not shot')}</span></div>
          {car.spin && <SpinViewer key={car.spin.version} carId={car.id} spin={car.spin} />}
          <Link className="btn ghost" to={`/owner/cars/${car.id}/spin`}>{car.spin ? t('管理车外 360（重拍、删除）', 'Manage the exterior 360 (reshoot, delete)') : t('拍一段绕车视频做车外 360', 'Film a walk-around for the exterior 360')}</Link>
        </section>

        <section className="card pad owner-media">
          <div className="sum"><strong>{t('车内全景（Insta360 X5）', 'Interior panorama (Insta360 X5)')}</strong><span className={`tag ${car.tour.length > 0 ? 'ok' : ''}`}>{car.tour.length > 0 ? t(`${car.tour.length} 个位置`, `${car.tour.length} spots`) : t('未拍', 'Not shot')}</span></div>
          <p className="hint">{t('每个车窗拍一段视频，一起上传；后台自动认出位置、盖掉拍摄者，生成可以在车里走动的漫游。', 'Shoot one clip from each window and upload them together; the site works out where each was taken, removes the person holding the camera and builds a walk-through.')}</p>
          {car.tour.length > 0 && <Suspense fallback={<div className="walk" />}><WalkViewer key={car.tourVersion} nodes={car.tour} /></Suspense>}
          <Link className="btn ghost" to={`/owner/cars/${car.id}/tour`}>{car.tour.length > 0 ? t('管理车内全景（提醒、补拍、改位置）', 'Manage the panorama (notes, reshoots, positions)') : t('上传车内全景视频', 'Upload panorama clips')}</Link>
        </section>
        <Link className="card pad owner-car" to={`/owner/cars/${car.id}/handovers`}>
          <div className="sum"><strong>{t('交接拍照', 'Handover photos')}</strong></div>
          <p className="hint">{t('取车、还车时双方各拍一组，用于对照追责。', 'A set at pick-up and at return, to compare if there\'s a dispute.')}</p>
        </Link>

        <h2 className="section-title">{t('3. 价格、规则和上架', '3. Price, rules and listing')}</h2>
        <CarForm key={data.car.id} data={data} aiEnabled={guide.data.aiEnabled} onSaved={reload} />
      </main>
    </div>
  )
}

function CarForm({ data, aiEnabled, onSaved }: { data: OwnerCar; aiEnabled: boolean; onSaved: () => void }) {
  const toast = useToast()
  const { t } = useLang()
  const term = useTerm()
  const [form, setForm] = useState<CarInputDto>(data.input)
  const [error, setError] = useState('')
  const [saves, setSaves] = useState(0)
  const set = (patch: Partial<CarInputDto>) => setForm({ ...form, ...patch })
  const save = async (e: FormEvent) => {
    e.preventDefault()
    setError('')
    try {
      setForm((await ownerApi.updateCar(data.car.id, form)).input)
      setSaves((n) => n + 1)
      toast(t('已保存', 'Saved'))
      onSaved()
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    }
  }
  // 翻译成英文：AI 把中文填的内容补上英文，填进表单的英文栏，不保存；车主检查后再点保存。
  const [translating, setTranslating] = useState(false)
  const translate = async () => {
    setError('')
    setTranslating(true)
    try {
      setForm(await ownerApi.translateCar(data.car.id, form))
      setSaves((n) => n + 1)
      toast(t('已填入英文，请检查后保存', 'English filled in. Check it, then save'))
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setTranslating(false)
    }
  }
  const text = (key: keyof CarInputDto, label: string, full = false) => (
    <label className={`field ${full ? 'full' : ''}`}>{label}<input value={String(form[key] ?? '')} onChange={(e) => set({ [key]: e.target.value })} /></label>
  )
  const num = (key: keyof CarInputDto, label: string) => (
    <label className="field">{label}<input inputMode="decimal" value={String(form[key] ?? '')} onChange={(e) => set({ [key]: e.target.value === '' ? undefined : Number(e.target.value) })} /></label>
  )
  const choose = (key: keyof typeof termOptions, label: string) => {
    const options = termOptions[key]
    const value = String(form[key] ?? '')
    return (
      <label className="field">{label}
        <select value={value} onChange={(e) => set({ [key]: e.target.value })}>
          {!options.includes(value) && <option value={value}>{value || '—'}</option>}
          {options.map((o) => <option key={o} value={o}>{term(o)}</option>)}
        </select>
      </label>
    )
  }
  const lines = (key: 'rules' | 'rulesEn', label: string, hint: string) => (
    <label className="field full">{label} <small>{hint}</small>
      <textarea value={(form[key] ?? []).join('\n')} onChange={(e) => set({ [key]: e.target.value.split('\n') })} />
    </label>
  )

  return (
    <form className="card pad" onSubmit={save}>
      <div className="grid">
        {text('name', t('车名', 'Car name'))}
        {choose('type', t('车型', 'Type'))}
        {num('seats', t('座位数', 'Seats'))}{num('bags', t('大行李箱数', 'Large suitcases'))}
        {choose('fuel', t('燃料', 'Fuel'))}{choose('transmission', t('变速箱', 'Transmission'))}{choose('drive', t('驱动', 'Drive'))}
        <label className="field">{t('示意图颜色', 'Picture colour')}<input type="color" value={form.color} onChange={(e) => set({ color: e.target.value })} /></label>
        {num('dailyRate', t('日租金（NZD）', 'Daily rate (NZD)'))}{num('minDays', t('最少天数', 'Minimum days'))}
        {num('minAge', t('最低年龄', 'Minimum age'))}{num('minLicenceYears', t('持照最少年数', 'Minimum years licensed'))}
        {text('kmIncludedZh', t('包含里程（中文）', 'Distance included (Chinese)'))}{text('kmIncludedEn', t('包含里程（英文，合同用）', 'Distance included (English)'))}
        {num('extraKmRate', t('超出里程单价（NZD/km）', 'Extra distance (NZD/km)'))}{num('bond', t('押金（NZD，不收填 0）', 'Bond (NZD, 0 if none)'))}
        {num('freeCancelDays', t('提前几天免费取消', 'Free cancellation (days before)'))}
        {text('roadside', t('道路救援（英文，合同用，例如 AA Roadside 0800 500 222）', 'Roadside assistance (English; goes in the agreement)'))}
        {text('fuelRule', t('油费规则（中文）', 'Fuel policy (Chinese)'))}{text('fuelRuleEn', t('油费规则（英文）', 'Fuel policy (English)'))}
        <PlacesField key={`p${saves}`} label={t('取车地点', 'Pick-up locations')} places={form.pickups ?? []} onChange={(pickups) => set({ pickups })} />
        <PlacesField key={`r${saves}`} label={t('还车地点', 'Return locations')} places={form.returns ?? []} onChange={(returns) => set({ returns })} />
        {lines('rules', t('车主规则（中文）', 'Owner\'s rules (Chinese)'), t('一行一条', 'one per line'))}
        {lines('rulesEn', t('车主规则（英文）', 'Owner\'s rules (English)'), t('一行一条', 'one per line'))}
        <label className="check full"><input type="checkbox" checked={!!form.snowChains} onChange={(e) => set({ snowChains: e.target.checked })} />{t('随车配雪链', 'Snow chains supplied')}</label>
        <label className="check full"><input type="checkbox" checked={!!form.listed} onChange={(e) => set({ listed: e.target.checked })} />{t('上架（资料都有效时，租户才能看到）', 'Listed (renters see it once all documents are valid)')}</label>
      </div>
      <p className="hint">{t(
        '英文页面显示英文栏的内容；英文栏空着时显示中文。可以自己填英文，也可以点「翻译成英文」让 AI 补上空着的英文（规则、油费规则、包含里程、地点），检查后再保存。想重新翻译某一项，先清空它的英文。',
        'The English page shows the English fields, or the Chinese when they\'re empty. Fill in the English yourself, or tap "Translate to English" to have the AI fill the empty English fields (rules, fuel policy, distance, places), then check and save. To retranslate an item, clear its English first.',
      )}</p>
      {error && <div className="flag bad">{error}</div>}
      <div className="row-end bar">
        {aiEnabled && (
          <button type="button" className="btn ghost" disabled={translating} onClick={translate}>
            {translating ? t('翻译中…', 'Translating…') : t('翻译成英文', 'Translate to English')}
          </button>
        )}
        <button className="btn" type="submit">{t('保存', 'Save')}</button>
      </div>
    </form>
  )
}

// 地点：一行一个，「中文 / English / 异地还车费」，费用可省略。
function PlacesField({ label, places, onChange }: { label: string; places: Place[]; onChange: (p: Place[]) => void }) {
  const { t } = useLang()
  const [text, setText] = useState(places.map((p) => [p.zh, p.en, p.fee ? String(p.fee) : ''].filter(Boolean).join(' / ')).join('\n'))
  return (
    <label className="field full">{label} <small>{t('一行一个：中文 / English / 异地还车费；英文可以先不写', 'one per line: Chinese / English / one-way fee; the English can be added later')}</small>
      <textarea
        value={text}
        onChange={(e) => {
          setText(e.target.value)
          onChange(e.target.value.split('\n').map((line) => line.split('/').map((s) => s.trim())).filter((p) => p[0])
            .map(([zh, en, fee]) => ({ zh, en: en ?? zh, fee: Number(fee) || 0 })))
        }}
      />
    </label>
  )
}
