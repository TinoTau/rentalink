import { useState } from 'react'
import { Link } from 'react-router-dom'
import { cars } from '../data/sampleCars'
import { recommend, type Recommendation } from '../lib/aiPicker'

export function AiPickerSheet({ onClose }: { onClose: () => void }) {
  const [text, setText] = useState('4 个人 7 月从基督城出发去皇后镇滑雪，10 天，两个大箱子')
  const [result, setResult] = useState<Recommendation[]>([])

  return (
    <div className="mask" onClick={(e) => e.target === e.currentTarget && onClose()}>
      <div className="sheet" role="dialog" aria-label="AI 选车">
        <div className="sheet-top">
          <h2>AI 选车助手</h2>
          <button className="chip" onClick={onClose}>关闭</button>
        </div>
        <p className="hint">说说你的行程：几个人、几月份、去哪里、带多少行李。</p>
        <textarea value={text} onChange={(e) => setText(e.target.value)} />
        <div className="row-end">
          <button className="btn" onClick={() => setResult(recommend(text, cars))}>推荐</button>
        </div>
        {result.map((r, i) => (
          <Link key={r.car.id} to={`/cars/${r.car.id}`} className={`rec ${r.fits ? '' : 'dim'}`} onClick={onClose}>
            <b>{i === 0 && r.fits ? '推荐 · ' : ''}{r.car.name} · ${r.car.dailyRate}/天</b>
            <small>{r.reasons.join('；')}</small>
          </Link>
        ))}
        <p className="hint">第一版用关键词规则模拟；正式版由后端调用 Claude Haiku 或 OpenAI mini 档模型，只在你们的车里挑。</p>
      </div>
    </div>
  )
}
