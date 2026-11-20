import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router-dom'
import App from './App.tsx'
import { ToastProvider } from './components/toast.tsx'
import { IntentDraftsProvider } from './intentDrafts.tsx'
import './styles/app.css'
import './styles/contract.css'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <ToastProvider>
        <IntentDraftsProvider>
          <App />
        </IntentDraftsProvider>
      </ToastProvider>
    </BrowserRouter>
  </StrictMode>,
)
