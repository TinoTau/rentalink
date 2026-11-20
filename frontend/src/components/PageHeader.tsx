import type { ReactNode } from 'react'

// 页头沿用 Trailink 账户页：左边标题和一行灰色说明，右边圆角按钮。
export function PageHeader({ title, sub, actions }: { title: string; sub?: string; actions?: ReactNode }) {
  return (
    <header className="head">
      <div>
        <h1>{title}</h1>
        {sub && <p>{sub}</p>}
      </div>
      {actions && <div className="head-actions">{actions}</div>}
    </header>
  )
}
