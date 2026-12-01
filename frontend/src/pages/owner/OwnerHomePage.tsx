import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { authApi, ownerApi, requestsApi } from '../../api/owner'
import { RequestRow } from './OwnerRequestsPage'
import { useSession } from '../../auth/session'
import { PageHeader } from '../../components/PageHeader'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'
import type { ComplianceItem } from '../../types'

// 车主首页：我的车、到期提醒（快到期 / 已过期就提醒重新拍摄提交），以及新增车辆。
export function OwnerHomePage() {
  const session = useSession()
  const { t } = useLang()
  const navigate = useNavigate()
  const { data: cars, error } = useLoad(ownerApi.cars, [])
  const { data: requests } = useLoad(requestsApi.list, [])
  const fresh = (requests ?? []).filter((r) => r.status === 'new')
  const [form, setForm] = useState({ id: '', name: '' })
  const [createError, setCreateError] = useState('')

  const create = async (e: FormEvent) => {
    e.preventDefault()
    setCreateError('')
    try {
      const car = await ownerApi.createCar(form)
      navigate(`/owner/cars/${car.car.id}`)
    } catch (err) {
      setCreateError(err instanceof Error ? err.message : String(err))
    }
  }
  const logout = async () => {
    await authApi.logout()
    session.set(null)
    navigate('/')
  }
  const reminders = (cars ?? []).flatMap((c) => c.compliance.filter((i) => i.state !== 'ok').map((i) => ({ car: c, item: i })))

  return (
    <div className="page">
      <PageHeader
        title={t(`你好，${session.user?.name ?? ''}`, `Hi, ${session.user?.name ?? ''}`)}
        sub={t('我的车', 'My cars')}
        actions={<><Link className="chip" to="/">{t('全部车辆', 'All cars')}</Link><Link className={`chip ${fresh.length > 0 ? 'primary' : ''}`} to="/owner/requests">{t('租车申请', 'Requests')}{fresh.length > 0 ? ` ${fresh.length}` : ''}</Link><Link className="chip" to="/owner/renters">{t('租户库', 'Renters')}</Link><Link className="chip" to="/owner/register">{t('登记簿', 'Register')}</Link><Link className="chip" to="/owner/profile">{t('我的资料', 'My details')}</Link><button className="chip" onClick={logout}>{t('退出', 'Sign out')}</button></>}
      />
      <main>
        {error && <div className="flag bad">{error}</div>}
        {fresh.length > 0 && (
          <section className="card pad">
            <h2>{t(`新的租车申请（${fresh.length}）`, `New rental requests (${fresh.length})`)}</h2>
            {fresh.map((r) => <RequestRow key={r.id} r={r} />)}
          </section>
        )}
        {reminders.length > 0 && (
          <section className="card pad">
            <h2>{t('到期提醒', 'Expiry reminders')}</h2>
            {reminders.map(({ car, item }) => (
              <Link key={car.id + item.key} to={item.key === 'tsl' ? '/owner/profile' : `/owner/cars/${car.id}`} className={`flag ${flagOf(item)} link-flag`}>
                {car.name} · {item.label}: {item.detail}
              </Link>
            ))}
          </section>
        )}
        {cars?.map((c) => (
          <Link key={c.id} to={`/owner/cars/${c.id}`} className="card pad owner-car with-thumb">
            {c.cover ? <img className="owner-thumb" src={c.cover} alt="" loading="lazy" /> : <div className="owner-thumb empty">{t('没有照片', 'No photo')}</div>}
            <div className="owner-car-body">
            <div className="sum">
              <strong>{c.name || c.id}</strong>
              <span className={`tag ${c.visible ? 'ok' : ''}`}>{c.visible ? t('租户可见', 'Visible to renters') : c.listed ? t('资料不全，未显示', 'Hidden: documents incomplete') : t('未上架', 'Not listed')}</span>
            </div>
            <div className="meta">
              <span>{c.plate || t('车牌未登记', 'No plate yet')}</span>
              {c.compliance.map((i) => <span key={i.key} className={`tag ${tagOf(i)}`}>{i.label}</span>)}
            </div>
            <div className="meta">
              <span>{t(`外观照片 ${c.photos} 张`, `${c.photos} exterior photos`)}</span>
              <span>{c.tourSpots > 0 ? t(`车内全景 ${c.tourSpots} 个位置`, `Panorama: ${c.tourSpots} spots`) : t('车内全景未拍', 'No panorama yet')}</span>
            </div>
            </div>
          </Link>
        ))}
        {cars?.length === 0 && <p className="hint">{t('还没有车。在下面新增一辆，然后按步骤拍资料。', 'No cars yet. Add one below, then shoot its documents step by step.')}</p>}

        <form className="card pad" onSubmit={create}>
          <h2>{t('新增车辆', 'Add a car')}</h2>
          <div className="grid">
            <label className="field">{t('车名', 'Car name')} <small>{t('例如', 'e.g.')} Toyota RAV4</small>
              <input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
            </label>
            <label className="field">{t('网址短名', 'Short name for the link')} <small>{t('小写字母和数字，例如 vellfire', 'lowercase letters and digits, e.g. vellfire')}</small>
              <input value={form.id} autoCapitalize="none" onChange={(e) => setForm({ ...form, id: e.target.value })} />
            </label>
          </div>
          {createError && <div className="flag bad">{createError}</div>}
          <div className="row-end"><button className="btn" type="submit">{t('新增', 'Add')}</button></div>
        </form>
      </main>
    </div>
  )
}

export function flagOf(item: ComplianceItem) {
  return item.state === 'soon' ? 'warn' : item.state === 'ok' ? 'ok' : 'bad'
}

export function tagOf(item: ComplianceItem) {
  return item.state === 'ok' ? 'ok' : item.state === 'soon' ? 'warn' : 'bad'
}
