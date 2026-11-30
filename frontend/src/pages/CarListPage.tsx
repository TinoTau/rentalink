import { useState } from 'react'
import { Link } from 'react-router-dom'
import { carsApi } from '../api/cars'
import { AiPickerSheet } from '../components/AiPickerSheet'
import { CarPicture } from '../components/CarPicture'
import { PageHeader } from '../components/PageHeader'
import { useLang, useTerm } from '../i18n'
import { placeName } from '../lib/places'
import { useLoad } from '../lib/useLoad'
import type { CarType } from '../types'

const filters: (CarType | 'all')[] = ['all', 'SUV', 'MPV', '小型车']

export function CarListPage() {
  const [filter, setFilter] = useState<CarType | 'all'>('all')
  const [aiOpen, setAiOpen] = useState(false)
  const { t, lang } = useLang()
  const term = useTerm()
  const { data: cars, error } = useLoad(carsApi.list, [])
  const list = (cars ?? []).filter((c) => filter === 'all' || c.type === filter)

  return (
    <div className="page">
      <PageHeader
        title={t('南岛自驾 · 我们的车', 'South Island self-drive · our cars')}
        sub={t('私人车辆自驾出租，不含司机、不做载客', 'Private cars for self-drive hire. No driver, no paid passengers')}
        actions={<><button className="chip primary" onClick={() => setAiOpen(true)}>{t('AI 选车', 'AI pick')}</button><Link className="chip" to="/owner">{t('车主', 'Owners')}</Link></>}
      />
      <main>
        <div className="bar">
          {filters.map((f) => (
            <button key={f} className={`chip ${filter === f ? 'on' : ''}`} onClick={() => setFilter(f)}>
              {f === 'all' ? t('全部', 'All') : term(f)}
            </button>
          ))}
        </div>
        {error && <div className="flag bad">{t('车辆列表加载失败：', 'Couldn\'t load the cars: ')}{error}</div>}
        {cars && list.length === 0 && <p className="hint">{t('暂时没有可租的车。', 'No cars available right now.')}</p>}
        {list.map((c) => (
          <Link key={c.id} to={`/cars/${c.id}`} className="card car-card">
            <div className="pic">{c.photos.length > 0 ? <img src={c.photos[0].src} alt={c.name} loading="lazy" /> : <CarPicture car={c} />}</div>
            <div className="car-body">
              <strong>{c.name}</strong> <span className="muted">{c.year ?? ''}</span>
              <div className="meta">
                <span>{t(`${c.seats} 座`, `${c.seats} seats`)}</span>
                <span>{t(`${c.bags} 个大箱`, `${c.bags} suitcases`)}</span>
                <span>{term(c.fuel)}</span><span>{term(c.drive)}</span>
              </div>
              <div className="meta">
                <span className="tag ok">{t(`${c.papers.fitnessType ?? 'WOF / COF'} / Rego / 保单有效`, `${c.papers.fitnessType ?? 'WOF / COF'} / rego / insurance valid`)}</span>
                <span className="tag">{t(`${placeName(c.pickups[0], lang)}取车`, `Pick up in ${placeName(c.pickups[0], lang)}`)}</span>
                {c.snowChains && <span className="tag">{t('配雪链', 'Snow chains')}</span>}
              </div>
              <div className="price"><b>${c.dailyRate}</b> {t('NZD / 天', 'NZD / day')} · {t('车主', 'Owner')} {c.owner.name}</div>
            </div>
          </Link>
        ))}
        <p className="hint">{t(
          '只展示车主自己和朋友的车，合同、付款、交车都在车主处当面办理。',
          'Only the owner\'s own and friends\' cars. The contract, payment and handover all happen in person with the owner.',
        )}</p>
      </main>
      {aiOpen && <AiPickerSheet cars={cars ?? []} onClose={() => setAiOpen(false)} />}
    </div>
  )
}
