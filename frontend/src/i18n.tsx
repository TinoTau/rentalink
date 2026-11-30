import { createContext, useContext, useEffect, useState, type ReactNode } from 'react'

// 界面语言：中文或英文。文字直接写在用的地方：t('中文', 'English')，不另建词条文件。
// 后端的提示文字、车辆资料按请求头 Accept-Language 返回对应语言（见 api/client.ts）。
// 选择记在浏览器里；第一次打开按浏览器语言，中文浏览器显示中文，其他显示英文。

export type Lang = 'zh' | 'en'

const STORAGE_KEY = 'rentalink.lang'

function initialLang(): Lang {
  try {
    const saved = localStorage.getItem(STORAGE_KEY)
    if (saved === 'zh' || saved === 'en') return saved
  } catch {
    // 浏览器不让用本地存储（例如隐私模式），按浏览器语言。
  }
  return navigator.language.toLowerCase().startsWith('zh') ? 'zh' : 'en'
}

let current: Lang = initialLang()

/** 当前语言。给不在 React 组件里的代码用（接口请求头）。 */
export function currentLang(): Lang {
  return current
}

export type T = (zh: string, en: string) => string

type LangState = { lang: Lang; setLang: (lang: Lang) => void; t: T }

const LangContext = createContext<LangState | null>(null)

export function LangProvider({ children }: { children: ReactNode }) {
  const [lang, setLangState] = useState<Lang>(current)
  useEffect(() => {
    document.documentElement.lang = lang === 'en' ? 'en-NZ' : 'zh-CN'
    document.title = lang === 'en' ? 'Rentalink · South Island self-drive' : 'Rentalink · 南岛自驾租车'
  }, [lang])
  const setLang = (next: Lang) => {
    current = next
    try {
      localStorage.setItem(STORAGE_KEY, next)
    } catch {
      // 记不住也没关系，这次打开仍然生效。
    }
    setLangState(next)
  }
  const t: T = (zh, en) => (lang === 'en' ? en : zh)
  return <LangContext.Provider value={{ lang, setLang, t }}>{children}</LangContext.Provider>
}

export function useLang(): LangState {
  const state = useContext(LangContext)
  if (!state) throw new Error('useLang must be used inside LangProvider')
  return state
}

/** 页头右上角的语言开关。 */
export function LangSwitch() {
  const { lang, setLang } = useLang()
  return (
    <button className="chip lang" onClick={() => setLang(lang === 'en' ? 'zh' : 'en')} aria-label={lang === 'en' ? '切换到中文' : 'Switch to English'}>
      {lang === 'en' ? '中文' : 'EN'}
    </button>
  )
}

/** 车型、燃料、变速箱、驱动这几项存的是固定的中文值，英文页面按这张表显示。 */
const terms: Record<string, string> = {
  小型车: 'Compact',
  汽油: 'Petrol',
  柴油: 'Diesel',
  油电混动: 'Hybrid',
  电动: 'Electric',
  自动: 'Automatic',
  手动: 'Manual',
  四驱: 'AWD',
  两驱: '2WD',
  不限: 'Unlimited',
}

export const termOptions = {
  type: ['SUV', 'MPV', '小型车'],
  fuel: ['汽油', '柴油', '油电混动', '电动'],
  transmission: ['自动', '手动'],
  drive: ['两驱', '四驱'],
}

export function useTerm() {
  const { lang } = useLang()
  return (value: string) => (lang === 'en' ? terms[value] ?? value : value)
}
