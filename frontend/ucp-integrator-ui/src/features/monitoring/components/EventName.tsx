import type { TFunction } from 'i18next'
import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import type { Delivery } from '../api/webhooksApi'

/** "Order 1042 · created": the order an event is about and which change it reports, linked to its record. */
export function EventName({ delivery, size = 'sm' }: { delivery: Delivery; size?: 'sm' | 'base' }) {
  const { t } = useTranslation()
  return (
    <Link
      to="/monitoring/webhooks/$deliveryId"
      params={{ deliveryId: delivery.id }}
      className={`${size === 'base' ? 'text-base' : 'text-sm'} font-bold underline decoration-rule underline-offset-4 hover:decoration-ink`}
    >
      {t('monitoring.event.name', { order: delivery.orderRef })}
      {' · '}
      <span className="font-semibold text-ink-muted">{eventKind(t, delivery.orderRevision)}</span>
    </Link>
  )
}

export const eventKind = (t: TFunction, revision: number) =>
  revision === 1 ? t('monitoring.event.created') : t('monitoring.event.updated', { revision })
