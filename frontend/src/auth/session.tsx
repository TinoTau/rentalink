import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'
import { Navigate, useLocation } from 'react-router-dom'
import { authApi } from '../api/owner'
import { Loading } from '../components/Loading'
import type { SessionUser } from '../types'

type Session = { user: SessionUser | null; loading: boolean; set: (user: SessionUser | null) => void }

const SessionContext = createContext<Session | null>(null)

/** 车主登录状态。打开页面时问一次 /api/auth/me；没登录是正常情况（租户都不登录）。 */
export function SessionProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<SessionUser | null>(null)
  const [loading, setLoading] = useState(true)
  useEffect(() => {
    authApi.me().then(setUser, () => setUser(null)).finally(() => setLoading(false))
  }, [])
  return <SessionContext.Provider value={{ user, loading, set: setUser }}>{children}</SessionContext.Provider>
}

export function useSession(): Session {
  const session = useContext(SessionContext)
  if (!session) throw new Error('useSession must be used inside SessionProvider')
  return session
}

/** 车主页面：没登录就去登录页，登录后回到原来的页面。 */
export function RequireOwner({ children }: { children: ReactNode }) {
  const { user, loading } = useSession()
  const location = useLocation()
  if (loading) return <Loading />
  if (!user) return <Navigate to={`/owner/login?next=${encodeURIComponent(location.pathname)}`} replace />
  return children
}
