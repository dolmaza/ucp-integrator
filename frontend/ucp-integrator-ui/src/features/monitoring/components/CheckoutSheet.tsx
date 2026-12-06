import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { Sheet } from '@/components/Sheet'
import type { MonitoringSummary } from '../api/monitoringApi'
import { share } from '../model/traffic'

const stages = ['created', 'ready', 'attempted', 'completed'] as const
const branches = ['escalated', 'failed', 'canceled'] as const

/**
 * Checkout sessions started in the window and how far each got: ruled bars that shorten stage by stage, each with its
 * count and share of the sessions created; then the side branches and the mandate reasons that refused completion.
 */
export function CheckoutSheet({ summary }: { summary: MonitoringSummary }) {
  const { t, i18n } = useTranslation()
  const numbers = new Intl.NumberFormat(i18n.language)
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: 0 })
  const { funnel, mandateRejections } = summary
  const created = funnel.created

  return (
    <Sheet title={t('monitoring.checkout.title')} intro={t('monitoring.checkout.intro')}>
      {created === 0 ? (
        <p className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">{t('monitoring.checkout.empty')}</p>
      ) : (
        <div className="grid lg:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
          <div className="flex flex-col gap-4 px-5 py-5 sm:px-6">
            <ol className="flex flex-col gap-3">
              {stages.map((stage) => {
                const count = funnel[stage]
                const ratio = share(count, created) ?? 0
                return (
                  <li key={stage} className="grid grid-cols-[minmax(0,1fr)_auto] items-baseline gap-x-4 gap-y-1">
                    <span className="text-sm font-semibold">{t(`monitoring.checkout.stages.${stage}`)}</span>
                    <span className="text-sm tabular-nums">
                      <strong className="font-bold">{numbers.format(count)}</strong>{' '}
                      <span className="ml-1 inline-block w-10 text-right text-ink-muted">{percent.format(ratio)}</span>
                    </span>
                    <span aria-hidden className="col-span-2 block h-3 bg-paper">
                      <span className="block h-full bg-navy-800" style={{ width: `${ratio * 100}%` }} />
                    </span>
                  </li>
                )
              })}
            </ol>
            <dl className="flex flex-wrap gap-x-6 gap-y-2 border-t border-rule-soft pt-3 text-sm">
              {branches.map((branch) => (
                <div key={branch} className="flex items-baseline gap-2">
                  <dt className="text-ink-muted">{t(`monitoring.checkout.branches.${branch}`)}</dt>
                  <dd className="font-bold tabular-nums">{numbers.format(funnel[branch])}</dd>
                </div>
              ))}
            </dl>
          </div>
          <div className="border-t border-rule-soft px-5 py-5 sm:px-6 lg:border-t-0 lg:border-l">
            <h3 className="text-sm font-bold">{t('monitoring.checkout.mandates.title')}</h3>
            {mandateRejections.length === 0 ? (
              <p className="mt-2 text-sm text-pretty text-ink-muted">{t('monitoring.checkout.mandates.empty')}</p>
            ) : (
              <ul className="mt-2 flex flex-col">
                {mandateRejections.map((rejection) => (
                  <li key={rejection.reason} className="border-b border-rule-soft last:border-b-0">
                    <Link
                      to="/audit"
                      search={{ operation: 'complete_checkout', outcome: 'refused', q: rejection.reason }}
                      className="flex min-h-11 items-center justify-between gap-4 text-sm hover:bg-paper"
                    >
                      <span className="min-w-0 font-mono text-xs break-all">{rejection.reason}</span>
                      <span className="font-bold tabular-nums">{numbers.format(rejection.count)}</span>
                    </Link>
                  </li>
                ))}
              </ul>
            )}
          </div>
        </div>
      )}
    </Sheet>
  )
}
