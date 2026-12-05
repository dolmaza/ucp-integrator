import { useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { PageHeading, ReadOnlyNote } from '@/components/PageHeading'
import { useCurrentAdmin } from '@/features/auth'
import type { MonitoringSearch, MonitoringWindow } from '../api/monitoringApi'
import { useDeliveries } from '../api/webhooksQueries'
import { canReplay } from '../model/webhooks'
import { DeadLettersSheet } from './DeadLettersSheet'
import { DeliveriesSheet } from './DeliveriesSheet'
import { TrafficDashboard } from './TrafficDashboard'

/**
 * The post's day book: the dead letters that need a hand first, then the gateway's traffic over a window, then the
 * ledger of every order event.
 */
export function MonitoringPage({ search = {} }: { search?: MonitoringSearch }) {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const deadLetters = useDeliveries('dead_lettered', 1)
  const admin = useCurrentAdmin()
  const mayReplay = canReplay(admin.data?.roles ?? [])
  const [notice, setNotice] = useState('')
  const [window, setWindow] = useState<MonitoringWindow>(search.window ?? '24h')

  const chooseWindow = (next: MonitoringWindow) => {
    setWindow(next)
    void navigate({ to: '.', search: { window: next }, replace: true })
  }

  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-8">
      <PageHeading title={t('monitoring.title')} lede={t('monitoring.lede')} />
      {deadLetters.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('monitoring.loading')}
        </p>
      ) : deadLetters.isError ? (
        <Alert>{t('monitoring.errors.load')}</Alert>
      ) : (
        <>
          {!mayReplay && deadLetters.data.total > 0 && <ReadOnlyNote>{t('monitoring.readOnly')}</ReadOnlyNote>}
          <DeadLettersSheet
            deliveries={deadLetters.data.items}
            total={deadLetters.data.total}
            canReplay={mayReplay}
            onReplayed={setNotice}
          />
        </>
      )}
      <TrafficDashboard window={window} onWindowChange={chooseWindow} />
      {deadLetters.isSuccess && <DeliveriesSheet />}
      <p role="status" className="sr-only">
        {notice}
      </p>
    </div>
  )
}
