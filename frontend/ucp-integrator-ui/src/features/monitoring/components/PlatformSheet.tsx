import { useTranslation } from 'react-i18next'
import { Sheet } from '@/components/Sheet'
import { Stamp } from '@/components/Stamp'
import type { MonitoringSummary } from '../api/monitoringApi'
import { formatMs, share } from '../model/traffic'

/** Matches the overview alert: a connector operation failing more than one call in ten, over enough calls to mean it. */
const failingShare = 0.1
const minCalls = 10

/** How the store's platform answered the connector, operation by operation (live calls only, not test runs). */
export function PlatformSheet({ summary }: { summary: MonitoringSummary }) {
  const { t, i18n } = useTranslation()
  const numbers = new Intl.NumberFormat(i18n.language)
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: 1 })

  return (
    <Sheet id="platform" title={t('monitoring.platform.title')} intro={t('monitoring.platform.intro')}>
      {summary.upstream.length === 0 ? (
        <p className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">{t('monitoring.platform.empty')}</p>
      ) : (
        <ul className="flex flex-col">
          {summary.upstream.map((operation) => {
            const failed = share(operation.failures, operation.calls) ?? 0
            const failing = operation.calls >= minCalls && failed > failingShare
            return (
              <li
                key={operation.operation}
                className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-1.5 border-b border-rule-soft px-5 py-3 last:border-b-0 sm:px-6 md:grid-cols-[minmax(0,1fr)_7rem_repeat(3,5.5rem)_8rem]"
              >
                <span className="min-w-0 font-mono text-xs break-all">{operation.operation}</span>
                <span className="justify-self-end md:justify-self-start">
                  {failing ? (
                    <Stamp tone="refused">{t('monitoring.platform.failing')}</Stamp>
                  ) : (
                    <Stamp tone="cleared">{t('monitoring.platform.answering')}</Stamp>
                  )}
                </span>
                <dl className="col-span-2 flex flex-wrap gap-x-4 text-xs text-ink-muted tabular-nums md:contents md:text-sm md:text-ink">
                  <Figure label={t('monitoring.platform.columns.calls')} value={numbers.format(operation.calls)} />
                  <Figure
                    label={t('monitoring.platform.columns.platformErrors')}
                    value={numbers.format(operation.platformErrors)}
                  />
                  <Figure
                    label={t('monitoring.platform.columns.failures')}
                    value={`${numbers.format(operation.failures)}${operation.failures > 0 ? ` · ${percent.format(failed)}` : ''}`}
                  />
                  <Figure
                    label={t('monitoring.platform.columns.time')}
                    value={`${formatMs(i18n.language, operation.averageMs)} / ${formatMs(i18n.language, operation.maxMs ?? null)}`}
                  />
                </dl>
              </li>
            )
          })}
        </ul>
      )}
    </Sheet>
  )
}

function Figure({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex gap-1 md:flex-col md:items-end md:gap-0">
      <dt className="md:text-xs md:text-ink-muted">{label}</dt>
      <dd className="whitespace-nowrap">{value}</dd>
    </div>
  )
}
