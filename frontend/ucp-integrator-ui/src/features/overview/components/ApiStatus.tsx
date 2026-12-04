import { useTranslation } from 'react-i18next'
import { useApiLiveness } from '../api/useApiLiveness'

export function ApiStatus() {
  const { t } = useTranslation()
  const { data: isAlive, isPending } = useApiLiveness()

  const label = isPending
    ? t('overview.apiStatus.checking')
    : isAlive
      ? t('overview.apiStatus.reachable')
      : t('overview.apiStatus.unreachable')

  return (
    <p role="status" aria-live="polite">
      {t('overview.apiStatus.label')}: {label}
    </p>
  )
}
