import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import { deliveryStatuses, pageSize, type DeliveryFilter } from '../api/webhooksApi'
import { useDeliveries } from '../api/webhooksQueries'
import { endpointHost } from '../model/webhooks'
import { DeliveryStamp } from './DeliveryStamp'
import { EventName } from './EventName'

const filters = ['all', ...deliveryStatuses] as const satisfies readonly DeliveryFilter[]

/** The ledger of every order event sent to agents, newest first, filtered by where each stands. */
export function DeliveriesSheet() {
  const { t, i18n } = useTranslation()
  const [filter, setFilter] = useState<DeliveryFilter>('all')
  const [page, setPage] = useState(1)
  const deliveries = useDeliveries(filter, page)
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })
  const numbers = new Intl.NumberFormat(i18n.language)
  const counts = deliveries.data?.counts ?? {}
  const countOf = (status: DeliveryFilter) =>
    status === 'all' ? Object.values(counts).reduce((sum, n) => sum + n, 0) : (counts[status] ?? 0)
  const total = deliveries.data?.total ?? 0
  const first = (page - 1) * pageSize + 1

  const choose = (next: DeliveryFilter) => {
    setFilter(next)
    setPage(1)
  }

  return (
    <Sheet title={t('monitoring.deliveries.title')} intro={t('monitoring.deliveries.intro')}>
      <div
        role="group"
        aria-label={t('monitoring.deliveries.filter')}
        className="flex flex-wrap gap-x-1 border-b border-rule px-3 py-1 sm:px-4"
      >
        {filters.map((status) => (
          <button
            key={status}
            type="button"
            aria-pressed={filter === status}
            onClick={() => choose(status)}
            className="inline-flex min-h-11 items-center gap-1.5 border-b-2 border-transparent px-2 text-sm text-ink-muted hover:text-ink aria-pressed:border-navy-900 aria-pressed:font-bold aria-pressed:text-ink"
          >
            {t(`monitoring.filters.${status}`)} <span className="tabular-nums">{numbers.format(countOf(status))}</span>
          </button>
        ))}
      </div>
      {deliveries.isPending ? (
        <p role="status" className="px-5 py-4 text-sm text-ink-muted sm:px-6">
          {t('monitoring.loading')}
        </p>
      ) : deliveries.isError ? (
        <div className="px-5 py-4 sm:px-6">
          <Alert>{t('monitoring.errors.load')}</Alert>
        </div>
      ) : deliveries.data.items.length === 0 ? (
        <p className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">
          {filter === 'all' ? t('monitoring.deliveries.empty') : t('monitoring.deliveries.emptyFiltered')}
        </p>
      ) : (
        <>
          <div
            aria-hidden
            className="caps hidden grid-cols-[minmax(0,1fr)_10rem_5rem_10rem] gap-x-4 border-b border-rule px-6 py-2 text-xs font-semibold tracking-[0.06em] text-ink-muted uppercase md:grid"
          >
            <span>{t('monitoring.deliveries.columns.event')}</span>
            <span>{t('monitoring.deliveries.columns.status')}</span>
            <span className="text-right">{t('monitoring.deliveries.columns.attempts')}</span>
            <span className="text-right">{t('monitoring.deliveries.columns.occurred')}</span>
          </div>
          <ul className="flex flex-col">
            {deliveries.data.items.map((delivery) => (
              <li
                key={delivery.id}
                className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-2 border-b border-rule-soft px-5 py-3.5 last:border-b-0 sm:px-6 md:grid-cols-[minmax(0,1fr)_10rem_5rem_10rem]"
              >
                <div className="min-w-0">
                  <EventName delivery={delivery} />
                  <p className="text-xs text-ink-muted">
                    {delivery.agentName ?? endpointHost(delivery.agentProfileUrl)}
                    <span className="block font-mono break-all sm:inline">
                      <span aria-hidden className="hidden sm:inline">
                        {' → '}
                      </span>
                      {endpointHost(delivery.url)}
                    </span>
                  </p>
                </div>
                <div>
                  <DeliveryStamp status={delivery.status} />
                </div>
                <p className="col-span-2 flex flex-wrap gap-x-4 text-xs text-ink-muted tabular-nums md:contents md:text-sm md:text-ink">
                  <span className="md:text-right">
                    <span className="md:sr-only">{t('monitoring.deliveries.columns.attempts')}: </span>
                    {delivery.attempts}
                  </span>
                  <span className="md:text-right">
                    <span className="md:sr-only">{t('monitoring.deliveries.columns.occurred')}: </span>
                    {dates.format(new Date(delivery.occurredAt))}
                  </span>
                </p>
              </li>
            ))}
          </ul>
          {total > pageSize && (
            <nav
              aria-label={t('monitoring.deliveries.pages')}
              className="flex flex-wrap items-center justify-between gap-3 border-t border-rule px-5 py-3 sm:px-6"
            >
              <p className="text-sm text-ink-muted tabular-nums">
                {t('monitoring.deliveries.range', {
                  first: numbers.format(first),
                  last: numbers.format(Math.min(first + pageSize - 1, total)),
                  total: numbers.format(total),
                })}
              </p>
              <div className="flex gap-2">
                <Button variant="secondary" disabled={page === 1} onClick={() => setPage(page - 1)}>
                  {t('monitoring.deliveries.newer')}
                </Button>
                <Button variant="secondary" disabled={page * pageSize >= total} onClick={() => setPage(page + 1)}>
                  {t('monitoring.deliveries.older')}
                </Button>
              </div>
            </nav>
          )}
        </>
      )}
    </Sheet>
  )
}
