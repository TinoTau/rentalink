import { useState } from 'react'
import { useParams } from 'react-router-dom'
import { handoverApi } from '../api/owner'
import { GuidedCapture } from '../components/GuidedCapture'
import { PageHeader } from '../components/PageHeader'
import { Loading } from '../components/Loading'
import { useLang, type T } from '../i18n'
import { useLoad } from '../lib/useLoad'
import type { Handover, Photo } from '../types'

const stages = [
  { key: 'pickup', zh: '取车', en: 'Pick-up' },
  { key: 'return', zh: '还车', en: 'Return' },
  { key: 'compare', zh: '对照', en: 'Compare' },
] as const

// 交接拍照（租户和车主都用这一页，不用登录）：光线好的地方按角度拍外观，最后拍仪表盘。
// 照片只记录取车、还车时的状态；车况和损伤由双方当面确认，系统不做判断。
export function HandoverPage() {
  const id = useParams().handoverId ?? ''
  const { t } = useLang()
  const { data, error, set } = useLoad(() => handoverApi.get(id), [id])
  const [stage, setStage] = useState<(typeof stages)[number]['key']>('pickup')
  if (error) return <div className="page"><main><div className="flag bad">{t('找不到这次交接：', 'Handover not found: ')}{error}</div></main></div>
  if (!data) return <Loading />

  const replace = (key: 'pickup' | 'return', photo: Photo) => {
    const list = data[key].filter((p) => p.angle !== photo.angle)
    set({ ...data, [key]: [...list, photo] } as Handover)
    return photo
  }

  return (
    <div className="page">
      <PageHeader title={t('交接拍照', 'Handover photos')} sub={`${data.carName} · ${data.plate} · ${t('租户', 'Renter')} ${data.renterName}`} />
      <main>
        <div className="flag warn">{t('照片用于记录取车和还车时的状态。车况和损伤由双方当面确认，系统不做判断。', 'These photos record the car at pick-up and return. Condition and any damage are agreed in person; the system doesn\'t judge them.')}</div>
        <div className="bar">
          {stages.map((s) => <button key={s.key} className={`chip ${stage === s.key ? 'on' : ''}`} onClick={() => setStage(s.key)}>{t(s.zh, s.en)}</button>)}
        </div>
        {stage !== 'compare' ? (
          <GuidedCapture
            key={stage}
            angles={data.angles}
            photos={data[stage]}
            aiEnabled={data.aiEnabled}
            carType={data.carType}
            upload={async (angle, file) => replace(stage, await handoverApi.upload(id, stage, angle, file))}
            confirmFuel={async (photo, eighths) => replace(stage, await handoverApi.confirmFuel(id, photo.id, eighths))}
          />
        ) : (
          <Compare data={data} t={t} />
        )}
      </main>
    </div>
  )
}

function Compare({ data, t }: { data: Handover; t: T }) {
  const at = (list: Photo[], angle: string) => list.find((p) => p.angle === angle)
  const time = (p?: Photo) => p ? new Date(p.createdAt).toLocaleString(t('zh-CN', 'en-NZ'), { timeZone: 'Pacific/Auckland' }) : t('未拍', 'Not taken')
  return (
    <>
      <DashboardSummary before={at(data.pickup, 'dashboard')} after={at(data.return, 'dashboard')} t={t} />
      {data.angles.map((a) => {
        const before = at(data.pickup, a.key)
        const after = at(data.return, a.key)
        return (
          <section key={a.key} className="card pad">
            <h2>{a.label}</h2>
            <div className="compare">
              {[{ label: t('取车', 'Pick-up'), p: before }, { label: t('还车', 'Return'), p: after }].map(({ label, p }) => (
                <figure key={label}>
                  {p ? <a href={p.src} target="_blank" rel="noreferrer"><img src={p.src} alt={`${label} ${a.label}`} /></a> : <div className="empty">{t('未拍', 'Not taken')}</div>}
                  <figcaption>{label} · {time(p)}</figcaption>
                  {p?.readings.odometerKm && <figcaption>{t('里程', 'Odometer')} {Number(p.readings.odometerKm).toLocaleString()} km · {t('油量', 'fuel')} {p.readings.fuel ?? '—'}{p.readings.rangeKm ? ` · ${t('续航', 'range')} ${p.readings.rangeKm} km` : ''}</figcaption>}
                </figure>
              ))}
            </div>
          </section>
        )
      })}
    </>
  )
}

// 仪表盘对照：取车和还车的里程、油量（按 1/8 格）、续航。数字是 AI 从照片读的，双方当面核对照片为准。
function DashboardSummary({ before, after, t }: { before?: Photo; after?: Photo; t: T }) {
  const num = (p: Photo | undefined, key: string) => {
    const v = p?.readings[key]
    return v == null || v === '' || Number.isNaN(Number(v)) ? undefined : Number(v)
  }
  const km = (v?: number) => (v === undefined ? '—' : `${v.toLocaleString()} km`)
  const fuel = (p?: Photo) => p?.readings.fuel ?? '—'
  const [odo1, odo2] = [num(before, 'odometerKm'), num(after, 'odometerKm')]
  const [f1, f2] = [num(before, 'fuelEighths'), num(after, 'fuelEighths')]
  const driven = odo1 !== undefined && odo2 !== undefined ? odo2 - odo1 : undefined
  const fuelDiff = f1 !== undefined && f2 !== undefined ? f2 - f1 : undefined
  const fuelNote =
    fuelDiff === undefined ? '' : fuelDiff === 0 ? t('和取车时一样', 'same as at pick-up')
      : fuelDiff < 0 ? t(`比取车时少 ${-fuelDiff}/8`, `${-fuelDiff}/8 less than at pick-up`)
      : t(`比取车时多 ${fuelDiff}/8`, `${fuelDiff}/8 more than at pick-up`)
  return (
    <section className="card pad">
      <h2>{t('里程和油量', 'Odometer and fuel')}</h2>
      <table className="dash-compare">
        <thead><tr><th /><th>{t('取车', 'Pick-up')}</th><th>{t('还车', 'Return')}</th><th /></tr></thead>
        <tbody>
          <tr><th>{t('里程', 'Odometer')}</th><td>{km(odo1)}</td><td>{km(odo2)}</td><td>{driven !== undefined && (driven >= 0 ? t(`行驶 ${driven.toLocaleString()} km`, `${driven.toLocaleString()} km driven`) : <span className="bad">{t('还车里程比取车少，请核对照片', 'Return reading is lower — check the photos')}</span>)}</td></tr>
          <tr><th>{t('油量', 'Fuel')}</th><td>{fuel(before)}</td><td>{fuel(after)}</td><td className={fuelDiff !== undefined && fuelDiff < 0 ? 'warn' : ''}>{fuelNote}</td></tr>
          <tr><th>{t('续航', 'Range')}</th><td>{km(num(before, 'rangeKm'))}</td><td>{km(num(after, 'rangeKm'))}</td><td /></tr>
        </tbody>
      </table>
      <p className="hint">{t('数字由 AI 从仪表盘照片读出，以照片为准，双方当面核对。', 'Read by the AI from the dashboard photos. The photos are what count; check them together.')}</p>
    </section>
  )
}
