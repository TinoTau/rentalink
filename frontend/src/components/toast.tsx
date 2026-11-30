import { createContext, useContext, useRef, useState, type ReactNode } from 'react'

const ToastContext = createContext<((text: string) => void) | null>(null)

export function ToastProvider({ children }: { children: ReactNode }) {
  const [text, setText] = useState('')
  const timer = useRef<number | undefined>(undefined)
  const show = (t: string) => {
    setText(t)
    window.clearTimeout(timer.current)
    timer.current = window.setTimeout(() => setText(''), 2400)
  }
  return (
    <ToastContext.Provider value={show}>
      {children}
      <div className={`toast ${text ? 'show' : ''}`} role="status">{text}</div>
    </ToastContext.Provider>
  )
}

export function useToast(): (text: string) => void {
  const show = useContext(ToastContext)
  if (!show) throw new Error('useToast must be used inside ToastProvider')
  return show
}
