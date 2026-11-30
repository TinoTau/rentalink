import { useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { authApi, ownerApi } from '../../api/owner'
import { useSession } from '../../auth/session'
import { DocumentCard } from '../../components/DocumentCard'
import { PageHeader } from '../../components/PageHeader'
import { useToast } from '../../components/toast'
import { useLang } from '../../i18n'
import { useLoad } from '../../lib/useLoad'

// 车主本人的资料：合同第 1 节用的姓名、地址、电话、邮箱，以及 TSL 证书（拍照识别）。
export function OwnerProfilePage() {
  const session = useSession()
  const toast = useToast()
  const { t } = useLang()
  const user = session.user!
  const [form, setForm] = useState({ name: user.name, fullName: user.fullName, tradingName: user.tradingName, address: user.address, phone: user.phone, email: user.email })
  const [error, setError] = useState('')
  const guide = useLoad(ownerApi.guide, [])
  const docs = useLoad(ownerApi.ownerDocuments, [])

  const save = async (e: FormEvent) => {
    e.preventDefault()
    setError('')
    try {
      session.set(await authApi.updateProfile(form))
      toast(t('已保存', 'Saved'))
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    }
  }
  const refreshUser = () => authApi.me().then(session.set)
  const input = (key: keyof typeof form, label: string, full = false) => (
    <label className={`field ${full ? 'full' : ''}`}>{label}
      <input value={form[key]} onChange={(e) => setForm({ ...form, [key]: e.target.value })} />
    </label>
  )

  return (
    <div className="page">
      <PageHeader title={t('我的资料', 'My details')} sub={t('合同第 1 节会预填这些内容', 'Pre-filled into section 1 of the contract')} actions={<Link className="chip" to="/owner">‹ {t('返回', 'Back')}</Link>} />
      <main>
        <form className="card pad" onSubmit={save}>
          <div className="grid">
            {input('name', t('称呼（页面上显示）', 'Display name'))}{input('fullName', t('法定全名（英文）', 'Full legal name'))}
            {input('tradingName', t('商号（没有可不填）', 'Trading name (optional)'))}{input('phone', t('电话', 'Phone'))}
            {input('email', t('邮箱', 'Email'))}{input('address', t('地址（英文）', 'Address'), true)}
          </div>
          {error && <div className="flag bad">{error}</div>}
          <div className="row-end"><button className="btn" type="submit">{t('保存', 'Save')}</button></div>
        </form>
        <p className="hint">TSL: {user.tslNumber || t('未登记', 'not registered')}{user.tslExpiry ? t(`，有效至 ${user.tslExpiry}`, `, valid until ${user.tslExpiry}`) : ''}</p>
        {guide.data && docs.data && guide.data.documents.filter((k) => k.scope === 'owner').map((k) => (
          <DocumentCard key={k.key} kind={k} document={docs.data!.find((d) => d.kind === k.key)} onChanged={refreshUser} />
        ))}
        <PasswordForm />
      </main>
    </div>
  )
}

// 改密码：要输入现在的密码，新密码至少 8 位、输两遍。
function PasswordForm() {
  const { t } = useLang()
  const toast = useToast()
  const [form, setForm] = useState({ current: '', password: '', again: '' })
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setError('')
    if (form.password !== form.again) return setError(t('两次输入的新密码不一样', 'The new passwords don\'t match'))
    setBusy(true)
    try {
      await authApi.changePassword(form.current, form.password)
      setForm({ current: '', password: '', again: '' })
      toast(t('密码已修改', 'Password changed'))
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    } finally {
      setBusy(false)
    }
  }
  const field = (key: keyof typeof form, label: string, autoComplete: string) => (
    <label className="field">{label}<input type="password" autoComplete={autoComplete} value={form[key]} onChange={(e) => setForm({ ...form, [key]: e.target.value })} /></label>
  )
  return (
    <form className="card pad" onSubmit={submit}>
      <h2>{t('修改密码', 'Change password')}</h2>
      <div className="grid">
        {field('current', t('现在的密码', 'Current password'), 'current-password')}
        {field('password', t('新密码（至少 8 位）', 'New password (8+ characters)'), 'new-password')}
        {field('again', t('再输一遍新密码', 'New password again'), 'new-password')}
      </div>
      {error && <div className="flag bad">{error}</div>}
      <button className="btn" type="submit" disabled={busy || !form.current || !form.password}>{t('修改密码', 'Change password')}</button>
    </form>
  )
}
