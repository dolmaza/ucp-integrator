import { useTranslation } from 'react-i18next'
import { ApiStatus } from './ApiStatus'

export function OverviewPage() {
  const { t } = useTranslation()

  return (
    <main className="mx-auto max-w-3xl p-6">
      <h1 className="text-2xl font-semibold">{t('app.name')}</h1>
      <ApiStatus />
    </main>
  )
}
