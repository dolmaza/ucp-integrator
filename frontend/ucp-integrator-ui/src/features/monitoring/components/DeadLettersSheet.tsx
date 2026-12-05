import type { TFunction } from 'i18next'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import type { Delivery } from '../api/webhooksApi'
import { useReplayDelivery } from '../api/webhooksQueries'
import { endpointHost, webhookErrorKey } from '../model/webhooks'
import { EventName } from './EventName'

type DeadLettersSheetProps = {
  deliveries: readonly Delivery[]
  total: number
  canReplay: boolean
  /** Announces each replay, since the line it was made on leaves the sheet. */
  onReplayed: (message: string) => void
}

/** Events whose retries ran out: the agent never heard of these changes until someone sends them again. */
export function DeadLettersSheet({ deliveries, total, canReplay, onReplayed }: DeadLettersSheetProps) {
  const { t, i18n } = useTranslation()
  const replay = useReplayDelivery()
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })
  const replaying = replay.isPending ? replay.variables : null

  const send = (delivery: Delivery) =>
    replay.mutate(delivery.id, {
      onSuccess: () => onReplayed(t('monitoring.deadLetters.replayed', { order: delivery.orderRef })),
    })

  return (
    <Sheet
      id="dead-letters"
      title={t('monitoring.deadLetters.title')}
      intro={total === 0 ? t('monitoring.deadLetters.introEmpty') : t('monitoring.deadLetters.intro', { count: total })}
      actions={
        total > 0 ? (
          <span className="hidden text-2xl font-extrabold tabular-nums [font-stretch:85%] sm:inline" aria-hidden>
            {total}
          </span>
        ) : undefined
      }
    >
      {replay.isError && (
        <div className="px-5 pt-4 sm:px-6">
          <Alert>{t(webhookErrorKey(replay.error))}</Alert>
        </div>
      )}
      {deliveries.length === 0 ? (
        <p className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">{t('monitoring.deadLetters.empty')}</p>
      ) : (
        <ul className="flex flex-col">
          {deliveries.map((delivery) => (
            <li
              key={delivery.id}
              className="grid gap-x-6 gap-y-3 border-b border-rule-soft px-5 py-4 last:border-b-0 sm:px-6 md:grid-cols-[minmax(0,1fr)_auto] md:items-center"
            >
              <div className="min-w-0">
                <EventName delivery={delivery} size="base" />
                <p className="mt-0.5 text-sm">
                  {delivery.agentName ?? endpointHost(delivery.agentProfileUrl)}
                  <span className="block font-mono break-all text-ink-muted sm:inline">
                    <span aria-hidden className="hidden sm:inline">
                      {' → '}
                    </span>
                    {endpointHost(delivery.url)}
                  </span>
                </p>
                <p className="mt-1 text-xs text-ink-muted tabular-nums">
                  {t('monitoring.deadLetters.gaveUp', {
                    count: delivery.attempts,
                    when: delivery.lastAttemptAt ? dates.format(new Date(delivery.lastAttemptAt)) : '',
                  })}
                  {' · '}
                  {lastAnswer(t, delivery)}
                </p>
              </div>
              {canReplay && (
                <Button
                  aria-label={t('monitoring.actions.replayNamed', { order: delivery.orderRef })}
                  disabled={replaying !== null}
                  onClick={() => send(delivery)}
                  className="justify-self-start"
                >
                  {replaying === delivery.id ? t('monitoring.actions.replaying') : t('monitoring.actions.replay')}
                </Button>
              )}
            </li>
          ))}
        </ul>
      )}
    </Sheet>
  )
}

/** What the endpoint said last: its status, or why it could not be reached. */
export const lastAnswer = (t: TFunction, delivery: Delivery) =>
  delivery.lastStatusCode !== null
    ? t('monitoring.answer.status', { code: delivery.lastStatusCode })
    : t('monitoring.answer.unreachable')
