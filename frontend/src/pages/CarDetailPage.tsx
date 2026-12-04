import { lazy, Suspense } from 'react'
import { Link, Navigate, useParams } from 'react-router-dom'
import { Loading } from '../components/Loading'
import { PageHeader } from '../components/PageHeader'
import { PhotoGallery } from '../components/PhotoGallery'
import { SpinViewer } from '../components/SpinViewer'
import { useLang, useTerm } from '../i18n'
import { placeName } from '../lib/places'
import { useCar } from '../lib/useCar'

// 车内漫游用 three.js，体积大，用到时再加载
const WalkViewer = lazy(() => import('../components/WalkViewer').then((m) => ({ default: m.WalkViewer })))

export function CarDetailPage() {
  const { car, error } = useCar(useParams().carId)
  const { t, lang } = useLang()
  const term = useTerm()
  if (error) return <Navigate to="/" replace />
  if (!car) return <Loading />
  const owner = car.owner
  const ins = car.insurance
  const list = (items: string[]) => items.join(t('、', ', '))

  const specs: [string, string][] = [
    [t('车型', 'Type'), term(car.type)],
    [t('座位', 'Seats'), String(car.seats)],
    [t('行李', 'Luggage'), t(`${car.bags} 个大箱`, `${car.bags} large suitcases`)],
    [t('燃料', 'Fuel'), term(car.fuel)],
    [t('变速箱', 'Transmission'), term(car.transmission)],
    [t('驱动', 'Drive'), term(car.drive)],
    [t('里程', 'Distance'), lang === 'en' ? car.kmIncluded.en : car.kmIncluded.zh],
    [t('油费', 'Fuel policy'), car.fuelRule],
    [t('取车', 'Pick-up'), list(car.pickups.map((p) => placeName(p, lang)))],
    [t('还车', 'Return'), list(car.returns.map((p) => placeName(p, lang) + (p.fee ? ` (+$${p.fee})` : '')))],
  ]
  const insRows: [string, string, number | null][] = [
    [t('保险公司', 'Insurer'), `${ins.insurer} · ${ins.coverType}`, null],
    [t('用途', 'Use'), ins.coversHire ? t('承保有偿出租', 'Covers hire for reward') : t('不承保出租', 'Does not cover hire'), ins.pages.use],
    [t('基本免赔额', 'Standard excess'), t(`$${ins.excess.toLocaleString()} / 次`, `$${ins.excess.toLocaleString()} per claim`), ins.pages.excess],
    [t('附加免赔', 'Extra excess'), ins.extraExcess ?? t('无', 'None'), ins.pages.excess],
    [t('驾驶人要求', 'Drivers'), ins.drivers, ins.pages.drivers],
    [t('保障', 'Cover'), ins.cover, null],
  ]

  // 证照：Rego、WOF / COF、保单、车主的 TSL；30 天内到期标「即将到期」
  const papers: [string, string | null | undefined, string | null][] = [
    ['Rego', car.papers.regoExpiry, null],
    [car.papers.fitnessType ?? 'WOF / COF', car.papers.wofExpiry, null],
    [t('保险', 'Insurance'), ins.expiry, t(`保单号 ${ins.policyRef}`, `Policy ${ins.policyRef}`)],
    [t('车主 TSL（运输服务执照）', 'Owner\'s TSL (transport service licence)'), car.papers.tslExpiry, t(`编号 ${owner.tsl}`, `No. ${owner.tsl}`)],
  ]
  const soon = (date: string) => (new Date(date).getTime() - Date.now()) / 86_400_000 < 30

  return (
    <div className="page">
      <PageHeader
        title={car.name}
        sub={`${car.year ?? ''}${car.colorName ? ` · ${car.colorName}` : ''} · ${t('车主', 'Owner')} ${owner.name} · TSL ${owner.tsl}`}
        actions={<Link className="chip" to="/">‹ {t('返回', 'Back')}</Link>}
      />
      <main>
        <PhotoGallery car={car} />
        <p className="hint">{t(
          '照片和全景经过自动校正（水平、亮度、白平衡），没有做局部修改，仅供参考。实际车况以取车时当面检查为准。',
          'Photos and panoramas are auto-corrected (level, brightness, white balance) with no local retouching, and are for reference only. The car\'s actual condition is what you check together at pick-up.',
        )}</p>
        <div className="card pad sum">
          <div><b className="big">${car.dailyRate}</b> <span className="muted">{t(`NZD / 天，最少 ${car.minDays} 天`, `NZD / day, minimum ${car.minDays} days`)}</span></div>
          <Link className="btn" to={`/cars/${car.id}/intent`}>{t('填写租赁意向', 'Request this car')}</Link>
        </div>

        {car.spin && (
          <section className="card pad">
            <h2>{t('车外 360°', 'Exterior 360°')}</h2>
            <SpinViewer key={car.spin.version} carId={car.id} spin={car.spin} />
          </section>
        )}

        {car.tour.length > 0 && (
          <section className="card pad">
            <h2>{t('车内全景', 'Inside the car')}</h2>
            {/* 漫游更新（新版本）时重建查看器 */}
            <Suspense fallback={<div className="walk" />}><WalkViewer key={car.tourVersion} nodes={car.tour} /></Suspense>
            {car.tour.some((n) => n.lowLight) && <p className="hint">{t('部分位置拍摄时光线偏暗，实际颜色可能更亮一些。', 'Some spots were shot in low light; real colours may be a little brighter.')}</p>}
          </section>
        )}

        <section className="card pad">
          <h2>{t('车辆信息', 'Details')}</h2>
          <dl className="specs">{specs.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>
        </section>

        <section className="card pad">
          <h2>{t('车辆证照', 'Registration and papers')}</h2>
          <div className="ins-row"><span>{t('品牌型号', 'Make and model')}</span><span>{[car.make, car.model, car.year].filter(Boolean).join(' ')}</span></div>
          <div className="ins-row"><span>{t('车牌', 'Plate')}</span><span className="plate">{car.plate}</span></div>
          {papers.map(([k, date, extra]) => (
            <div className="ins-row" key={k}>
              <span>{k}</span>
              <span>
                <span className={`tag ${date && soon(date) ? 'warn' : 'ok'}`}>{date && soon(date) ? t('即将到期', 'Expiring soon') : t('有效', 'Valid')}</span>{' '}
                {date ? t(`有效至 ${date}`, `valid until ${date}`) : ''}
                {extra && <span className="muted">{date ? ' · ' : ''}{extra}</span>}
              </span>
            </div>
          ))}
          {car.papers.odometerKm != null && (
            <div className="ins-row"><span>{t('里程表', 'Odometer')}</span><span>{car.papers.odometerKm.toLocaleString()} km{car.papers.odometerReadOn && <span className="muted"> · {t(`${car.papers.odometerReadOn} 读数`, `read on ${car.papers.odometerReadOn}`)}</span>}</span></div>
          )}
          <p className="hint">{t(
            '以上由车主拍 Rego 标签、WOF / COF 标签、保单和仪表盘，AI 识别、车主核对后发布。任何一项过期或缺失，车辆不会出现在列表里。取车时可以对照车上的标签核实。',
            'From photos of the Rego label, WOF / COF label, policy and dashboard, read by AI and checked by the owner. A car with anything expired or missing isn\'t listed. You can check them against the labels on the car at pick-up.',
          )}</p>
        </section>

        <section className="card pad">
          <h2>{t('车主规则', 'Owner\'s rules')}</h2>
          <ul className="plain">
            {car.rules.map((r) => <li key={r}>{r}</li>)}
            <li>{t(`租车年龄 ${car.minAge} 岁以上，持照满 ${car.minLicenceYears} 年`, `Drivers ${car.minAge}+ with a licence held for ${car.minLicenceYears}+ years`)}</li>
            <li>{t(`取车前 ${car.freeCancelDays} 天以上免费取消`, `Free cancellation up to ${car.freeCancelDays} days before pick-up`)}</li>
          </ul>
        </section>

        <section className="card pad">
          <h2>{t('保险摘要', 'Insurance summary')} <span className="tag">{t('AI 解读', 'AI summary')}</span></h2>
          <div className={`flag ${ins.coversHire ? 'good' : 'bad'}`}>
            {ins.coversHire ? t('保单承保有偿出租用途', 'The policy covers hire for reward') : t('保单未承保出租用途，车辆不应上架', 'The policy doesn\'t cover hire; this car shouldn\'t be listed')}
          </div>
          {insRows.map(([k, v, page]) => (
            <div className="ins-row" key={k}><span>{k}</span><span>{v}{page && <PageLink pdf={ins.pdf} page={page} />}</span></div>
          ))}
          <div className="ins-row">
            <span>{t('不赔的情况', 'Not covered')}</span>
            <span>{ins.exclusions.map((e) => <span key={e} className="block">{e}</span>)}<PageLink pdf={ins.pdf} page={ins.pages.exclusions} /></span>
          </div>
          {ins.pdf && <a className="btn ghost full-btn" href={ins.pdf} target="_blank" rel="noreferrer">{t('查看保单原文（PDF）', 'Read the full policy (PDF)')}</a>}
          <p className="hint">{t(
            '由 AI 从车主上传的保单中提取、车主核对后发布，仅供参考，以保单原文为准。',
            'Extracted by AI from the owner\'s policy and checked by the owner. For reference only; the policy wording prevails.',
          )}</p>
        </section>

        <section className="card pad">
          <h2>{t('南岛路况提示', 'South Island driving tips')}</h2>
          <ul className="plain">
            <li>
              {t(
                '冬季（约 5–10 月）过 Arthur\'s Pass、Lewis Pass、Haast Pass、Crown Range 前查 NZTA 路况；Milford Road 冬季按规定须带雪链。',
                'In winter (about May–October) check NZTA road conditions before Arthur\'s Pass, Lewis Pass, Haast Pass or the Crown Range; Milford Road requires snow chains in winter.',
              )}
              {car.snowChains ? t('本车随车配雪链。', ' This car comes with snow chains.') : <b>{t('本车未配雪链，冬季不建议走高山山口。', ' This car has no snow chains; avoid alpine passes in winter.')}</b>}
            </li>
            <li>{t('新西兰靠左行驶；单车道桥看清让行标志；乡村路段注意牛羊。', 'Drive on the left; check the give-way signs at one-lane bridges; watch for stock on rural roads.')}</li>
            <li>{t('不可开车坐渡轮去北岛。', 'The car may not take the ferry to the North Island.')}</li>
          </ul>
        </section>
        <p className="hint">{t(
          '本网站只展示车辆信息。车况好不好、要不要租，请自己判断；合同、付款、交车都在车主处当面办理。',
          'This site only shows information. Whether the car suits you is your call; the contract, payment and handover all happen in person with the owner.',
        )}</p>
      </main>
    </div>
  )
}

// 页码链接：桌面浏览器会跳到对应页；手机上打开 PDF 后自己翻到这一页。
function PageLink({ pdf, page }: { pdf: string | null; page: number }) {
  const { t } = useLang()
  if (!pdf) return null
  return <a className="src" href={`${pdf}#page=${page}`} target="_blank" rel="noreferrer"> {t(`保单第 ${page} 页`, `policy p.${page}`)}</a>
}
