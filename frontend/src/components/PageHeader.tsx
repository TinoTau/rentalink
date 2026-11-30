import type { ReactNode } from 'react'
import { LangSwitch } from '../i18n'

// 页头沿用 Trailink 账户页：左边标题和一行灰色说明，右边圆角按钮。语言开关在每一页的右上角。
export function PageHeader({ title, sub, actions }: { title: string; sub?: string; actions?: ReactNode }) {
  return (
    <header className="head">
      <div>
        <h1>{title}</h1>
        {sub && <p>{sub}</p>}
      </div>
      <div className="head-actions">{actions}<LangSwitch /></div>
    </header>
  )
}
