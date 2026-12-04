import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import '@fontsource-variable/noto-sans/wdth.css'
import '@fontsource-variable/noto-sans-georgian/standard.css'
import '@fontsource-variable/noto-sans-mono/index.css'
import { App } from '@/app/App'
import '@/shared/i18n/i18n'
import './index.css'

const root = document.getElementById('root')
if (!root) throw new Error('Root element #root is missing from index.html')

createRoot(root).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
