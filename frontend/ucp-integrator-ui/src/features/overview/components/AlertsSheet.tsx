import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { Stamp } from '@/components/Stamp'
import { useMonitoringAlerts, type MonitoringAlert } from '../api/useMonitoringAlerts'

/** Where each alert is followed up: the traffic that tripped it, the calls that failed, or the setting behind it. */
const destinations = {
  gateway_errors: { to: '/audit', search: { outcome: 'failed' }, hash: undefined, label: 'audit' },
  upstream_failures: { to: '/monitoring', search: {}, hash: 'platform', label: 'platform' },
  dead_letters: { to: '/monitoring', search: {}, hash: 'dead-letters', label: 'deadLetters' },
  slow_responses: { to: '/monitoring', search: {}, hash: 'traffic', label: 'traffic' },
  unsigned_requests: { to: '/security', search: {}, hash: undefined, label: 'security' },
  sms_budget: { to: '/identity', search: {}, hash: undefined, label: 'identity' },
} as const

/**
 * What needs a hand now, judged on the last quarter hour: one ruled line per alert with its reading and the
 * threshold it crossed, or a single cleared line when nothing does.
 */
export function AlertsSheet() {
  const { t } = useTranslation()
  const alerts = useMonitoringAlerts()

  return (
    <section aria-labelledby="alerts-title" className="border border-rule bg-sheet">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1 border-b-2 border-dashed border-rule px-5 py-4 sm:px-6">
        <h2 id="alerts-title" className="text-base font-bold">
          {t('overview.alerts.title')}
        </h2>
        {alerts.isSuccess && (
          <p className="text-xs text-ink-muted">
            {t('overview.alerts.window', { minutes: alerts.data.windowMinutes })}
          </p>
        )}
      </div>
      <div role="status" aria-live="polite">
        {alerts.isPending ? (
          <p className="px-5 py-4 text-sm text-ink-muted sm:px-6">{t('overview.alerts.checking')}</p>
        ) : alerts.isError ? (
          <p className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">{t('overview.alerts.unavailable')}</p>
        ) : alerts.data.alerts.length === 0 ? (
          <div className="flex flex-wrap items-center justify-between gap-4 px-5 py-4 sm:px-6">
            <p className="text-sm text-pretty text-ink-muted">{t('overview.alerts.none')}</p>
            <Stamp tone="cleared">{t('overview.alerts.clear')}</Stamp>
          </div>
        ) : (
          <ul className="flex flex-col">
            {alerts.data.alerts.map((alert) => (
              <AlertLine key={alert.code} alert={alert} />
            ))}
          </ul>
        )}
      </div>
    </section>
  )
}

function AlertLine({ alert }: { alert: MonitoringAlert }) {
  const { t, i18n } = useTranslation()
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: 1 })
  const numbers = new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 0 })
  const isRate = alert.code === 'gateway_errors' || alert.code === 'upstream_failures'
  const format = (value: number) => (isRate ? percent.format(value) : numbers.format(value))
  const destination = destinations[alert.code as keyof typeof destinations] ?? destinations.slow_responses
  const critical = alert.severity === 'critical'

  return (
    <li className="grid grid-cols-[minmax(0,1fr)_auto] items-start gap-x-4 gap-y-2 border-b border-rule-soft px-5 py-4 last:border-b-0 sm:px-6">
      <div className="min-w-0">
        <p className="text-sm font-bold">
          {t(`overview.alerts.codes.${alert.code}.title`, { defaultValue: alert.code })}
        </p>
        <p className="mt-1 text-sm text-pretty text-ink-muted">
          {t(`overview.alerts.codes.${alert.code}.detail`, {
            value: format(alert.value),
            threshold: format(alert.threshold),
            count: alert.value,
            defaultValue: '',
          })}
        </p>
        <Link
          to={destination.to}
          search={destination.search}
          hash={destination.hash}
          className="mt-1 inline-flex min-h-11 items-center text-sm font-semibold underline decoration-rule underline-offset-4 hover:decoration-ink"
        >
          {t(`overview.alerts.follow.${destination.label}`)}
        </Link>
      </div>
      <Stamp tone={critical ? 'refused' : 'pending'}>
        {t(critical ? 'overview.alerts.critical' : 'overview.alerts.warning')}
      </Stamp>
    </li>
  )
}
