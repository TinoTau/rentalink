import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router-dom'
import App from './App.tsx'
import { SessionProvider } from './auth/session.tsx'
import { LangProvider } from './i18n.tsx'
import { ToastProvider } from './components/toast.tsx'
import { IntentDraftsProvider } from './intentDrafts.tsx'
import './styles/app.css'
import './styles/contract.css'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <LangProvider>
      <SessionProvider>
        <ToastProvider>
          <IntentDraftsProvider>
            <App />
          </IntentDraftsProvider>
        </ToastProvider>
      </SessionProvider>
      </LangProvider>
    </BrowserRouter>
  </StrictMode>,
)
