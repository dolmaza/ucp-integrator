import { useTranslation } from 'react-i18next'
import { Sheet } from '@/components/Sheet'
import type { MonitoringSummary, MonitoringWindow } from '../api/monitoringApi'
import { bucketFormat, formatMs, share } from '../model/traffic'
import { TrafficPlot } from './TrafficPlot'

/** The window's tally as one ruled totals line, then the traffic drawn bucket by bucket, then the same as a table. */
export function TrafficSheet({ summary, window }: { summary: MonitoringSummary; window: MonitoringWindow }) {
  const { t, i18n } = useTranslation()
  const numbers = new Intl.NumberFormat(i18n.language)
  const percent = new Intl.NumberFormat(i18n.language, {
    style: 'percent',
    minimumFractionDigits: 1,
    maximumFractionDigits: 1,
  })
  const { totals } = summary
  const rate = (part: number) => {
    const value = share(part, totals.requests)
    return value === null ? null : percent.format(value)
  }

  const figures = [
    { key: 'calls', value: numbers.format(totals.requests), note: null },
    { key: 'refused', value: numbers.format(totals.refused), note: rate(totals.refused) },
    { key: 'rejected', value: numbers.format(totals.rejected), note: rate(totals.rejected) },
    { key: 'failed', value: numbers.format(totals.failed), note: rate(totals.failed) },
    { key: 'p50', value: formatMs(i18n.language, totals.p50Ms), note: null },
    { key: 'p95', value: formatMs(i18n.language, totals.p95Ms), note: null },
  ] as const

  return (
    <Sheet id="traffic" title={t('monitoring.traffic.title')} intro={t('monitoring.traffic.intro')}>
      {/* The window's tally as one ruled ledger line: label beside figure on phones, a row of right-aligned columns wider up. */}
      <dl className="border-b border-rule lg:grid lg:grid-cols-6">
        {figures.map((figure) => (
          <div
            key={figure.key}
            className="flex items-baseline justify-between gap-4 border-rule-soft px-5 py-2 not-last:border-b sm:px-6 lg:flex-col lg:items-end lg:gap-0.5 lg:py-3 lg:not-last:border-r lg:not-last:border-b-0"
          >
            <dt className="text-sm text-ink-muted lg:text-xs">{t(`monitoring.traffic.totals.${figure.key}`)}</dt>
            <dd className="text-right text-lg font-extrabold whitespace-nowrap tabular-nums [font-stretch:85%] lg:text-xl">
              {figure.value}
              {figure.note && (
                <>
                  {' '}
                  <span className="ml-1 text-sm font-normal text-ink-muted">{figure.note}</span>
                </>
              )}
            </dd>
          </div>
        ))}
      </dl>
      <div className="px-5 py-5 sm:px-6">
        {totals.requests === 0 ? (
          <p className="text-sm text-pretty text-ink-muted">{t('monitoring.traffic.empty')}</p>
        ) : (
          <TrafficPlot series={summary.series} window={window} />
        )}
      </div>
      {totals.requests > 0 && <TrafficTable summary={summary} window={window} />}
    </Sheet>
  )
}

function TrafficTable({ summary, window }: { summary: MonitoringSummary; window: MonitoringWindow }) {
  const { t, i18n } = useTranslation()
  const numbers = new Intl.NumberFormat(i18n.language)
  const when = bucketFormat(i18n.language, window)

  return (
    <details className="group border-t border-rule">
      <summary className="flex min-h-11 cursor-pointer items-center px-5 text-sm font-semibold underline decoration-rule underline-offset-4 hover:decoration-ink sm:px-6">
        {t('monitoring.traffic.table')}
      </summary>
      <div className="max-h-80 overflow-y-auto border-t border-rule-soft">
        <table className="w-full text-sm tabular-nums">
          <thead className="sticky top-0 bg-sheet text-xs text-ink-muted">
            <tr className="border-b border-rule">
              <th scope="col" className="px-5 py-2 text-left font-semibold sm:px-6">
                {t('monitoring.traffic.columns.from')}
              </th>
              <th scope="col" className="px-3 py-2 text-right font-semibold">
                {t('monitoring.traffic.totals.calls')}
              </th>
              <th scope="col" className="px-3 py-2 text-right font-semibold">
                {t('monitoring.traffic.totals.rejected')}
              </th>
              <th scope="col" className="px-3 py-2 text-right font-semibold">
                {t('monitoring.traffic.totals.failed')}
              </th>
              <th scope="col" className="px-5 py-2 text-right font-semibold sm:px-6">
                p95
              </th>
            </tr>
          </thead>
          <tbody>
            {summary.series
              .filter((b) => b.requests > 0)
              .map((b) => (
                <tr key={b.start} className="border-b border-rule-soft last:border-b-0">
                  <th scope="row" className="px-5 py-2 text-left font-normal sm:px-6">
                    {when.format(new Date(b.start))}
                  </th>
                  <td className="px-3 py-2 text-right">{numbers.format(b.requests)}</td>
                  <td className="px-3 py-2 text-right">{numbers.format(b.rejected)}</td>
                  <td className="px-3 py-2 text-right">{numbers.format(b.failed)}</td>
                  <td className="px-5 py-2 text-right sm:px-6">{formatMs(i18n.language, b.p95Ms)}</td>
                </tr>
              ))}
          </tbody>
        </table>
      </div>
    </details>
  )
}
