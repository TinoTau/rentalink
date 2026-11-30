import { useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { ownerApi } from '../../api/owner'
import { PageHeader } from '../../components/PageHeader'
import { useToast } from '../../components/toast'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'

// 交接：取车时当面新建一次，把链接发给租户（或直接用车主的手机拍）。取车、还车各拍一组。
export function OwnerHandoversPage() {
  const carId = useParams().carId ?? ''
  const { data, error, reload } = useLoad(() => ownerApi.handovers(carId), [carId])
  const [renter, setRenter] = useState('')
  const [createError, setCreateError] = useState('')
  const toast = useToast()
  const { t } = useLang()

  const create = async (e: FormEvent) => {
    e.preventDefault()
    setCreateError('')
    try {
      await ownerApi.createHandover(carId, renter)
      setRenter('')
      reload()
    } catch (err) {
      setCreateError(err instanceof Error ? err.message : String(err))
    }
  }
  const copy = async (id: string) => {
    const url = `${window.location.origin}/handover/${id}`
    try {
      await navigator.clipboard.writeText(url)
      toast(t('链接已复制，发给租户即可', 'Link copied. Send it to the renter.'))
    } catch {
      window.prompt(t('复制这个链接发给租户：', 'Copy this link for the renter:'), url)
    }
  }

  return (
    <div className="page">
      <PageHeader title={t('交接拍照', 'Handover photos')} sub={t('取车、还车各拍一组，用于对照', 'One set at pick-up and one at return, to compare')} actions={<Link className="chip" to={`/owner/cars/${carId}`}>‹ {t('返回', 'Back')}</Link>} />
      <main>
        <form className="card pad" onSubmit={create}>
          <h2>{t('新建交接', 'New handover')}</h2>
          <label className="field">{t('租户姓名', 'Renter name')}<input value={renter} onChange={(e) => setRenter(e.target.value)} /></label>
          {createError && <div className="flag bad">{createError}</div>}
          <div className="row-end"><button className="btn" type="submit">{t('新建', 'Create')}</button></div>
          <p className="hint">{t('拿到链接的人不用登录就能拍照和查看这次交接，请只发给这位租户。', 'Anyone with the link can take and view this handover\'s photos without signing in, so only send it to this renter.')}</p>
        </form>
        {error && <div className="flag bad">{error}</div>}
        {data?.map((h) => (
          <section key={h.id} className="card pad">
            <div className="sum">
              <strong>{h.renterName}</strong>
              <span className="muted">{new Date(h.createdAt).toLocaleDateString(t('zh-CN', 'en-NZ'), { timeZone: 'Pacific/Auckland' })}</span>
            </div>
            <div className="meta">
              <span className={`tag ${h.pickup.length === h.angles.length ? 'ok' : ''}`}>{t('取车', 'Pick-up')} {h.pickup.length}/{h.angles.length}</span>
              <span className={`tag ${h.return.length === h.angles.length ? 'ok' : ''}`}>{t('还车', 'Return')} {h.return.length}/{h.angles.length}</span>
            </div>
            <div className="bar">
              <Link className="btn ghost" to={`/handover/${h.id}`}>{t('打开', 'Open')}</Link>
              <button className="chip" onClick={() => copy(h.id)}>{t('复制链接给租户', 'Copy link for renter')}</button>
            </div>
          </section>
        ))}
      </main>
    </div>
  )
}
