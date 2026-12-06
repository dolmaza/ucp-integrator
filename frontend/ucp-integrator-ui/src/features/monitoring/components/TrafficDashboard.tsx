import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { windows, type MonitoringWindow } from '../api/monitoringApi'
import { useMonitoringSummary } from '../api/monitoringQueries'
import { BreakdownSheet } from './BreakdownSheet'
import { CheckoutSheet } from './CheckoutSheet'
import { PlatformSheet } from './PlatformSheet'
import { TrafficSheet } from './TrafficSheet'

type TrafficDashboardProps = { window: MonitoringWindow; onWindowChange: (window: MonitoringWindow) => void }

/** The gateway's traffic over a window: one switch above the sheets it scopes, so their numbers always agree. */
export function TrafficDashboard({ window, onWindowChange }: TrafficDashboardProps) {
  const { t } = useTranslation()
  const summary = useMonitoringSummary(window)

  return (
    <div className="flex flex-col gap-8">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-lg font-bold">{t('monitoring.dashboard.title')}</h2>
        <div
          role="group"
          aria-label={t('monitoring.dashboard.window')}
          className="flex border border-navy-900 bg-sheet"
        >
          {windows.map((option) => (
            <button
              key={option}
              type="button"
              aria-pressed={window === option}
              onClick={() => onWindowChange(option)}
              className="min-h-11 min-w-16 px-3 text-sm font-semibold tabular-nums not-last:border-r not-last:border-navy-900 hover:bg-paper aria-pressed:bg-navy-900 aria-pressed:text-white"
            >
              {t(`monitoring.dashboard.windows.${option}`)}
            </button>
          ))}
        </div>
      </div>
      {summary.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('monitoring.dashboard.loading')}
        </p>
      ) : summary.isError ? (
        <Alert>{t('monitoring.errors.loadSummary')}</Alert>
      ) : (
        // A refetch keeps the previous render, dimmed, rather than blanking the charts.
        <div
          aria-busy={summary.isPlaceholderData}
          className={`flex flex-col gap-8 transition-opacity duration-200 ${summary.isPlaceholderData ? 'opacity-60' : ''}`}
        >
          <TrafficSheet summary={summary.data} window={window} />
          <CheckoutSheet summary={summary.data} />
          <BreakdownSheet summary={summary.data} />
          <PlatformSheet summary={summary.data} />
        </div>
      )}
    </div>
  )
}
