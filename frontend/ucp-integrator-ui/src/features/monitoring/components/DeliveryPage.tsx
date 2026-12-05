import { Link } from '@tanstack/react-router'
import { ArrowLeft } from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import { useCurrentAdmin } from '@/features/auth'
import { isApiError } from '@/shared/api/httpClient'
import type { Delivery } from '../api/webhooksApi'
import { useDelivery, useReplayDelivery } from '../api/webhooksQueries'
import { canReplay, webhookErrorKey } from '../model/webhooks'
import { lastAnswer } from './DeadLettersSheet'
import { DeliveryStamp } from './DeliveryStamp'
import { eventKind } from './EventName'

export function DeliveryPage({ deliveryId }: { deliveryId: string }) {
  const { t } = useTranslation()
  const delivery = useDelivery(deliveryId)

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8">
      <Link
        to="/monitoring"
        // A way back, not the current page: only the navigation marks where you are.
        activeOptions={{ exact: true }}
        className="inline-flex min-h-11 items-center gap-2 self-start text-sm font-semibold underline decoration-rule underline-offset-4 hover:decoration-ink"
      >
        <ArrowLeft aria-hidden className="size-4" strokeWidth={2} />
        {t('monitoring.record.back')}
      </Link>
      {delivery.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('monitoring.loading')}
        </p>
      ) : delivery.isError ? (
        <Alert>
          {t(isApiError(delivery.error, 404) ? 'monitoring.errors.Webhook_NotFound' : 'monitoring.errors.load')}
        </Alert>
      ) : (
        <DeliveryRecord delivery={delivery.data} />
      )}
    </div>
  )
}

function DeliveryRecord({ delivery }: { delivery: Delivery }) {
  const { t, i18n } = useTranslation()
  const admin = useCurrentAdmin()
  const replay = useReplayDelivery()
  const [notice, setNotice] = useState('')
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'medium' })
  const at = (value: string | null) =>
    value === null ? (
      t('monitoring.record.never')
    ) : (
      <span className="tabular-nums">{dates.format(new Date(value))}</span>
    )

  const send = () =>
    replay.mutate(delivery.id, {
      onSuccess: () => setNotice(t('monitoring.deadLetters.replayed', { order: delivery.orderRef })),
    })

  return (
    <>
      <header className="flex flex-col gap-3">
        <div className="flex flex-wrap items-center gap-x-5 gap-y-3">
          <h1 className="min-w-0 text-2xl font-extrabold break-words text-balance [font-stretch:85%]">
            {t('monitoring.event.name', { order: delivery.orderRef })}
            {' · '}
            <span className="text-ink-muted">{eventKind(t, delivery.orderRevision)}</span>
          </h1>
          <DeliveryStamp status={delivery.status} />
        </div>
        <p className="text-sm text-pretty text-ink-muted">{t(`monitoring.record.meaning.${delivery.status}`)}</p>
        {delivery.status === 'dead_lettered' && canReplay(admin.data?.roles ?? []) && (
          <div className="flex flex-col gap-3 pt-1">
            {replay.isError && <Alert>{t(webhookErrorKey(replay.error))}</Alert>}
            <Button className="self-start" disabled={replay.isPending} onClick={send}>
              {replay.isPending ? t('monitoring.actions.replaying') : t('monitoring.actions.replay')}
            </Button>
          </div>
        )}
      </header>
      <Sheet title={t('monitoring.record.title')}>
        <dl className="grid gap-x-8 gap-y-4 px-5 py-5 text-sm sm:grid-cols-2 sm:px-6">
          <Fact label={t('monitoring.record.agent')}>
            {delivery.agentName ?? t('monitoring.record.unknownAgent')}
            <span className="block font-mono text-xs break-all text-ink-muted">{delivery.agentProfileUrl}</span>
          </Fact>
          <Fact label={t('monitoring.record.endpoint')}>
            <span className="font-mono text-xs break-all">{delivery.url}</span>
          </Fact>
          <Fact label={t('monitoring.record.occurred')}>{at(delivery.occurredAt)}</Fact>
          <Fact label={t('monitoring.record.attempts')}>
            <span className="tabular-nums">{delivery.attempts}</span>
          </Fact>
          <Fact label={t('monitoring.record.lastAttempt')}>
            {at(delivery.lastAttemptAt)}
            {delivery.lastAttemptAt !== null && <span className="block text-ink-muted">{lastAnswer(t, delivery)}</span>}
          </Fact>
          <Fact
            label={delivery.status === 'delivered' ? t('monitoring.record.delivered') : t('monitoring.record.next')}
          >
            {delivery.status === 'delivered'
              ? at(delivery.deliveredAt)
              : delivery.status === 'pending'
                ? at(delivery.nextAttemptAt)
                : t('monitoring.record.noMore')}
          </Fact>
          {delivery.lastError !== null && (
            <Fact label={t('monitoring.record.error')} wide>
              <span className="font-mono text-xs break-words">{delivery.lastError}</span>
            </Fact>
          )}
          <Fact label={t('monitoring.record.webhookId')} wide>
            <span className="font-mono text-xs break-all">{delivery.id}</span>
          </Fact>
        </dl>
      </Sheet>
      <p role="status" className="sr-only">
        {notice}
      </p>
    </>
  )
}

function Fact({ label, children, wide = false }: { label: string; children: ReactNode; wide?: boolean }) {
  return (
    <div className={`min-w-0 ${wide ? 'sm:col-span-2' : ''}`}>
      <dt className="caps text-xs font-semibold tracking-[0.06em] text-ink-muted uppercase">{label}</dt>
      <dd className="mt-1">{children}</dd>
    </div>
  )
}
