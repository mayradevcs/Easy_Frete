import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import App from './App.tsx'
import { purgeLegacyTokenStorage } from './services/tokenStore'

// Remove tokens/perfis gravados no navegador por versões antigas antes de qualquer renderização.
purgeLegacyTokenStorage()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
