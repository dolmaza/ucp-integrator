import { Link } from '@tanstack/react-router'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Sheet } from '@/components/Sheet'
import type { MonitoringSummary } from '../api/monitoringApi'
import { formatMs, share } from '../model/traffic'

const views = ['operation', 'agent', 'transport'] as const
type View = (typeof views)[number]

type Row = {
  key: string
  label: string
  mono: boolean
  requests: number
  rejected: number
  failed: number
  p95Ms: number | null
  search: { operation?: string; agent?: string; transport?: 'rest' | 'mcp' }
}

function hostOf(url: string) {
  try {
    return new URL(url).host
  } catch {
    return url
  }
}

/** Where the traffic went and where it failed: by operation, by agent or by transport, each row opening the audit log. */
export function BreakdownSheet({ summary }: { summary: MonitoringSummary }) {
  const { t, i18n } = useTranslation()
  const [view, setView] = useState<View>('operation')
  const numbers = new Intl.NumberFormat(i18n.language)
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: 1 })

  const rows: Row[] =
    view === 'operation'
      ? summary.byOperation.map((r) => ({ ...r, label: r.key, mono: true, search: { operation: r.key } }))
      : view === 'transport'
        ? summary.byTransport.map((r) => ({
            ...r,
            label: t(`monitoring.breakdown.transports.${r.key}`, { defaultValue: r.key }),
            mono: false,
            // The API only reports the transports the gateway speaks.
            search: { transport: r.key as 'rest' | 'mcp' },
          }))
        : summary.byAgent.map((r) => ({
            ...r,
            key: r.profileUrl,
            label: r.name ?? hostOf(r.profileUrl),
            mono: r.name === null,
            search: { agent: r.profileUrl },
          }))

  return (
    <Sheet title={t('monitoring.breakdown.title')} intro={t('monitoring.breakdown.intro')}>
      <div
        role="group"
        aria-label={t('monitoring.breakdown.by')}
        className="flex flex-wrap gap-x-1 border-b border-rule px-3 py-1 sm:px-4"
      >
        {views.map((option) => (
          <button
            key={option}
            type="button"
            aria-pressed={view === option}
            onClick={() => setView(option)}
            className="inline-flex min-h-11 items-center border-b-2 border-transparent px-2 text-sm text-ink-muted hover:text-ink aria-pressed:border-navy-900 aria-pressed:font-bold aria-pressed:text-ink"
          >
            {t(`monitoring.breakdown.views.${option}`)}
          </button>
        ))}
      </div>
      {rows.length === 0 ? (
        <p className="px-5 py-4 text-sm text-ink-muted sm:px-6">{t('monitoring.breakdown.empty')}</p>
      ) : (
        <div className="overflow-x-auto">
          <table className="w-full text-sm tabular-nums">
            <thead className="text-xs text-ink-muted">
              <tr className="border-b border-rule">
                <th scope="col" className="px-5 py-2 text-left font-semibold sm:px-6">
                  {t(`monitoring.breakdown.views.${view}`)}
                </th>
                <th scope="col" className="px-2 py-2 text-right sm:px-3 font-semibold">
                  {t('monitoring.traffic.totals.calls')}
                </th>
                <th scope="col" className="hidden px-3 py-2 text-right font-semibold sm:table-cell">
                  {t('monitoring.traffic.totals.rejected')}
                </th>
                <th scope="col" className="px-2 py-2 text-right sm:px-3 font-semibold">
                  {t('monitoring.traffic.totals.failed')}
                </th>
                <th scope="col" className="py-2 pr-5 pl-2 text-right font-semibold sm:px-6">
                  p95
                </th>
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => {
                const failedShare = share(row.failed, row.requests)
                return (
                  <tr key={row.key} className="border-b border-rule-soft last:border-b-0">
                    <th scope="row" className="px-5 py-1 text-left font-normal sm:px-6">
                      <Link
                        to="/audit"
                        search={row.search}
                        className={`inline-flex min-h-11 items-center break-words underline decoration-rule underline-offset-4 hover:decoration-ink ${row.mono ? 'font-mono text-xs' : ''}`}
                      >
                        {row.label}
                      </Link>
                    </th>
                    <td className="px-2 py-1 text-right whitespace-nowrap sm:px-3">
                      {numbers.format(row.requests)}
                      <span className="block text-xs text-ink-muted sm:hidden">
                        {t('monitoring.breakdown.rejectedShort', {
                          count: row.rejected,
                          value: numbers.format(row.rejected),
                        })}
                      </span>
                    </td>
                    <td className="hidden px-3 py-1 text-right sm:table-cell">{numbers.format(row.rejected)}</td>
                    <td className="px-2 py-1 text-right whitespace-nowrap sm:px-3">
                      {numbers.format(row.failed)}
                      {failedShare !== null && row.failed > 0 && (
                        <span className="block sm:inline">
                          {' '}
                          <span className="ml-1 text-xs text-ink-muted">{percent.format(failedShare)}</span>
                        </span>
                      )}
                    </td>
                    <td className="py-1 pr-5 pl-2 text-right whitespace-nowrap sm:px-6">
                      {formatMs(i18n.language, row.p95Ms)}
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}
    </Sheet>
  )
}
