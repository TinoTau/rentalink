import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useLang } from '../i18n'
import { recommend, type Recommendation } from '../lib/aiPicker'
import type { Car } from '../types'

export function AiPickerSheet({ cars, onClose }: { cars: Car[]; onClose: () => void }) {
  const { t } = useLang()
  const [text, setText] = useState(t('4 个人 7 月从基督城出发去皇后镇滑雪，10 天，两个大箱子', '4 people, skiing in Queenstown in July from Christchurch, 10 days, two big suitcases'))
  const [result, setResult] = useState<Recommendation[]>([])

  return (
    <div className="mask" onClick={(e) => e.target === e.currentTarget && onClose()}>
      <div className="sheet" role="dialog" aria-label={t('AI 选车', 'AI pick')}>
        <div className="sheet-top">
          <h2>{t('AI 选车助手', 'AI car picker')}</h2>
          <button className="chip" onClick={onClose}>{t('关闭', 'Close')}</button>
        </div>
        <p className="hint">{t('说说你的行程：几个人、几月份、去哪里、带多少行李。', 'Tell us about your trip: how many people, which month, where to, how much luggage.')}</p>
        <textarea value={text} onChange={(e) => setText(e.target.value)} />
        <div className="row-end">
          <button className="btn" onClick={() => setResult(recommend(text, cars, t))}>{t('推荐', 'Suggest')}</button>
        </div>
        {result.map((r, i) => (
          <Link key={r.car.id} to={`/cars/${r.car.id}`} className={`rec ${r.fits ? '' : 'dim'}`} onClick={onClose}>
            <b>{i === 0 && r.fits ? t('推荐 · ', 'Best match · ') : ''}{r.car.name} · ${r.car.dailyRate}{t('/天', '/day')}</b>
            <small>{r.reasons.join(t('；', '; '))}</small>
          </Link>
        ))}
        <p className="hint">{t('目前按关键词规则推荐，只在我们的车里挑。', 'Suggestions use simple keyword rules and only pick from our cars.')}</p>
      </div>
    </div>
  )
}
