import { useTranslation } from 'react-i18next'
import { Stamp } from '@/components/Stamp'
import type { DeliveryStatus } from '../api/webhooksApi'
import { statusTone } from '../model/webhooks'

export function DeliveryStamp({ status }: { status: DeliveryStatus }) {
  const { t } = useTranslation()
  return <Stamp tone={statusTone[status]}>{t(`monitoring.status.${status}`)}</Stamp>
}
