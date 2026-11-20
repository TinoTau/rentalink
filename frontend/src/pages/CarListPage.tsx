import { useState } from 'react'
import { Link } from 'react-router-dom'
import { AiPickerSheet } from '../components/AiPickerSheet'
import { CarPicture } from '../components/CarPicture'
import { PageHeader } from '../components/PageHeader'
import { cars, ownerOf } from '../data/sampleCars'
import type { CarType } from '../types'

const filters: (CarType | 'all')[] = ['all', 'SUV', 'MPV', '小型车']

export function CarListPage() {
  const [filter, setFilter] = useState<CarType | 'all'>('all')
  const [aiOpen, setAiOpen] = useState(false)
  const list = cars.filter((c) => filter === 'all' || c.type === filter)

  return (
    <div className="page">
      <PageHeader
        title="南岛自驾 · 我们的车"
        sub="私人车辆自驾出租，不含司机、不做载客"
        actions={<button className="chip primary" onClick={() => setAiOpen(true)}>AI 选车</button>}
      />
      <main>
        <div className="bar">
          {filters.map((f) => (
            <button key={f} className={`chip ${filter === f ? 'on' : ''}`} onClick={() => setFilter(f)}>
              {f === 'all' ? '全部' : f}
            </button>
          ))}
        </div>
        {list.map((c) => (
          <Link key={c.id} to={`/cars/${c.id}`} className="card car-card">
            <div className="pic">{c.photos.length > 0 ? <img src={c.photos[0].src} alt={c.name} loading="lazy" /> : <CarPicture car={c} />}</div>
            <div className="car-body">
              <strong>{c.name}</strong> <span className="muted">{c.year}</span>
              <div className="meta"><span>{c.seats} 座</span><span>{c.bags} 个大箱</span><span>{c.fuel}</span><span>{c.drive}</span></div>
              <div className="meta">
                <span className="tag ok">WOF / Rego 有效</span>
                <span className="tag">{c.pickups[0].zh}取车</span>
                {c.snowChains && <span className="tag">配雪链</span>}
              </div>
              <div className="price"><b>${c.dailyRate}</b> NZD / 天 · 车主 {ownerOf(c).name}</div>
            </div>
          </Link>
        ))}
        <p className="hint">车辆、价格、保单均为示例数据。只展示车主自己和朋友的车，合同、付款、交车都在车主处当面办理。</p>
      </main>
      {aiOpen && <AiPickerSheet onClose={() => setAiOpen(false)} />}
    </div>
  )
}
