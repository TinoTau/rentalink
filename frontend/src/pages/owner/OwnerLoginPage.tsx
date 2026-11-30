import { useState, type FormEvent } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { authApi } from '../../api/owner'
import { useSession } from '../../auth/session'
import { PageHeader } from '../../components/PageHeader'
import { useLang } from '../../i18n'

// 车主登录 / 注册。租户不需要账户。注册要邀请码（服务器配置了才需要），只给自己和朋友用。
export function OwnerLoginPage() {
  const [mode, setMode] = useState<'login' | 'register'>('login')
  const [form, setForm] = useState({ username: '', password: '', name: '', inviteCode: '' })
  const [error, setError] = useState('')
  const session = useSession()
  const { t } = useLang()
  const navigate = useNavigate()
  const next = useSearchParams()[0].get('next') ?? '/owner'

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setError('')
    try {
      const user = mode === 'login'
        ? await authApi.login({ username: form.username, password: form.password })
        : await authApi.register(form)
      session.set(user)
      navigate(next, { replace: true })
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err))
    }
  }
  const input = (key: keyof typeof form, label: string, type = 'text') => (
    <label className="field">{label}
      <input type={type} value={form[key]} autoComplete={key === 'password' ? (mode === 'login' ? 'current-password' : 'new-password') : key} onChange={(e) => setForm({ ...form, [key]: e.target.value })} />
    </label>
  )

  return (
    <div className="page">
      <PageHeader
        title={mode === 'login' ? t('车主登录', 'Owner sign in') : t('车主注册', 'Owner sign up')}
        sub={t('登记车辆、拍资料、上传全景、交接拍照', 'Register cars, shoot documents, upload panoramas, handover photos')}
        actions={<Link className="chip" to="/">‹ {t('车辆列表', 'Cars')}</Link>}
      />
      <main>
        <form className="card pad" onSubmit={submit}>
          {input('username', t('用户名', 'Username'))}
          {input('password', t('密码', 'Password'), 'password')}
          {mode === 'register' && <>{input('name', t('称呼（页面上显示）', 'Display name'))}{input('inviteCode', t('邀请码', 'Invite code'))}</>}
          {error && <div className="flag bad">{error}</div>}
          <button className="btn" type="submit">{mode === 'login' ? t('登录', 'Sign in') : t('注册', 'Sign up')}</button>
          <button type="button" className="chip" onClick={() => setMode(mode === 'login' ? 'register' : 'login')}>
            {mode === 'login' ? t('没有账户？注册', 'No account? Sign up') : t('已有账户？登录', 'Have an account? Sign in')}
          </button>
        </form>
      </main>
    </div>
  )
}
