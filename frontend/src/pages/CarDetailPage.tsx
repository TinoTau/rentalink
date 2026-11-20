import { Link, Navigate, useParams } from 'react-router-dom'
import { PageHeader } from '../components/PageHeader'
import { PanoramaViewer } from '../components/PanoramaViewer'
import { PhotoGallery } from '../components/PhotoGallery'
import { findCar, ownerOf } from '../data/sampleCars'
import { tourPanoramas, useTour } from '../lib/tourApi'

export function CarDetailPage() {
  const carId = useParams().carId ?? ''
  const car = findCar(carId)
  const tour = useTour(carId)
  if (!car) return <Navigate to="/" replace />
  const tourPanos = tour.state ? tourPanoramas(tour.state) : []
  const panoramas = [...tourPanos, ...car.panoramas]
  const owner = ownerOf(car)
  const ins = car.insurance

  const specs: [string, string][] = [
    ['车型', car.type], ['座位', `${car.seats} 座`], ['行李', `${car.bags} 个大箱`], ['燃料', car.fuel],
    ['变速箱', car.transmission], ['驱动', car.drive], ['里程', car.kmIncluded.zh], ['油费', car.fuelRule],
    ['取车', car.pickups.map((p) => p.zh).join('、')], ['还车', car.returns.map((p) => p.zh).join('、')],
  ]
  const insRows: [string, string, number | null][] = [
    ['保险公司', `${ins.insurer} · ${ins.coverType}`, null],
    ['用途', ins.coversHire ? '承保有偿出租' : '不承保出租', ins.pages.use],
    ['基本免赔额', `$${ins.excess.toLocaleString()} / 次`, ins.pages.excess],
    ['附加免赔', ins.extraExcess ?? '无', ins.pages.excess],
    ['驾驶人要求', ins.drivers, ins.pages.drivers],
    ['保障', ins.cover, null],
  ]

  return (
    <div className="page">
      <PageHeader title={car.name} sub={`${car.year} · 车主 ${owner.name} · TSL ${owner.tsl}`} actions={<Link className="chip" to="/">‹ 返回</Link>} />
      <main>
        <PhotoGallery car={car} />
        <div className="card pad sum">
          <div><b className="big">${car.dailyRate}</b> <span className="muted">NZD / 天，最少 {car.minDays} 天</span></div>
          <Link className="btn" to={`/cars/${car.id}/intent`}>填写租赁意向</Link>
        </div>

        {panoramas.length > 0 && (
          <section className="card pad">
            <h2>车内全景</h2>
            {/* 漫游更新（新版本）时重建查看器，默认显示漫游 */}
            <PanoramaViewer key={tour.state?.version ?? 0} panoramas={panoramas} />
            {tour.error && <p className="hint">车内漫游暂时加载不了：{tour.error}</p>}
          </section>
        )}

        <section className="card pad">
          <h2>车辆信息</h2>
          <dl className="specs">{specs.map(([k, v]) => <div key={k}><dt>{k}</dt><dd>{v}</dd></div>)}</dl>
        </section>

        <section className="card pad">
          <h2>车主规则</h2>
          <ul className="plain">
            {car.rules.map((r) => <li key={r}>{r}</li>)}
            <li>租车年龄 {car.minAge} 岁以上，持照满 {car.minLicenceYears} 年</li>
            <li>取车前 {car.freeCancelDays} 天以上免费取消</li>
          </ul>
        </section>

        <section className="card pad">
          <h2>保险摘要 <span className="tag">AI 解读</span></h2>
          <div className={`flag ${ins.coversHire ? 'good' : 'bad'}`}>
            {ins.coversHire ? '保单承保有偿出租用途' : '保单未承保出租用途，车辆不应上架'}
          </div>
          {insRows.map(([k, v, page]) => (
            <div className="ins-row" key={k}><span>{k}</span><span>{v}{page && <PageLink pdf={ins.pdf} page={page} />}</span></div>
          ))}
          <div className="ins-row">
            <span>不赔的情况</span>
            <span>{ins.exclusions.map((e) => <span key={e} className="block">{e}</span>)}<PageLink pdf={ins.pdf} page={ins.pages.exclusions} /></span>
          </div>
          <a className="btn ghost full-btn" href={ins.pdf} target="_blank" rel="noreferrer">查看保单原文（PDF）</a>
          <p className="hint">由 AI 从车主上传的保单中提取、车主核对后发布，仅供参考，以保单原文为准。</p>
        </section>

        <section className="card pad">
          <h2>南岛路况提示</h2>
          <ul className="plain">
            <li>冬季（约 5–10 月）过 Arthur's Pass、Lewis Pass、Haast Pass、Crown Range 前查 NZTA 路况；Milford Road 冬季按规定须带雪链。
              {car.snowChains ? '本车随车配雪链。' : <b>本车未配雪链，冬季不建议走高山山口。</b>}</li>
            <li>新西兰靠左行驶；单车道桥看清让行标志；乡村路段注意牛羊。</li>
            <li>不可开车坐渡轮去北岛。</li>
          </ul>
        </section>
        <p className="hint">车主：<Link to={`/owner/cars/${car.id}/tour`}>上传车内全景视频</Link>（还没有登录，后续加上）</p>
      </main>
    </div>
  )
}

// 页码链接：桌面浏览器会跳到对应页；手机上打开 PDF 后自己翻到这一页。
function PageLink({ pdf, page }: { pdf: string; page: number }) {
  return <a className="src" href={`${pdf}#page=${page}`} target="_blank" rel="noreferrer"> 保单第 {page} 页</a>
}
