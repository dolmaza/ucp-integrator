import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'

/** The phase the console is built to; steps delivered by it link to their area instead of a promise. */
const builtPhase = 4

const routes = {
  connector: '/connector',
  settings: '/settings',
  fulfillment: '/fulfillment',
  agents: '/agents',
} as const

const steps = [
  { key: 'connect', area: 'connector', phase: 2 },
  { key: 'map', area: 'connector', phase: 2 },
  { key: 'publish', area: 'connector', phase: 2 },
  { key: 'store', area: 'settings', phase: 3 },
  { key: 'shipping', area: 'fulfillment', phase: 3 },
  { key: 'agents', area: 'agents', phase: 4 },
  { key: 'payments', area: 'payments', phase: 5 },
] as const

export function SetupPath() {
  const { t } = useTranslation()

  return (
    <section aria-labelledby="setup-path-title" className="border border-rule bg-sheet">
      <h2 id="setup-path-title" className="border-b-2 border-dashed border-rule px-5 py-4 text-base font-bold sm:px-6">
        {t('overview.path.title')}
      </h2>
      <table className="w-full border-collapse text-sm">
        <thead className="sr-only sm:not-sr-only">
          <tr className="border-b border-rule-soft text-left text-xs text-ink-muted">
            <th scope="col" className="w-16 px-5 py-2.5 font-semibold sm:px-6">
              {t('overview.path.step')}
            </th>
            <th scope="col" className="px-2 py-2.5 font-semibold">
              {t('overview.path.what')}
            </th>
            <th scope="col" className="px-2 py-2.5 font-semibold">
              {t('overview.path.where')}
            </th>
            <th scope="col" className="px-5 py-2.5 text-right font-semibold sm:px-6">
              {t('overview.path.when')}
            </th>
          </tr>
        </thead>
        <tbody>
          {steps.map((step, index) => (
            <tr
              key={step.key}
              className="grid grid-cols-[3rem_1fr] border-b border-rule-soft last:border-0 sm:table-row"
            >
              <td className="row-span-3 px-5 py-3.5 align-top text-xl font-extrabold tabular-nums [font-stretch:75%] sm:px-6 sm:text-lg">
                {index + 1}
              </td>
              <td className="px-2 pt-3.5 font-semibold sm:py-3.5">{t(`overview.path.steps.${step.key}`)}</td>
              <td className="px-2 pt-1 text-ink-muted sm:py-3.5">{t(`nav.areas.${step.area}`)}</td>
              <td className="px-2 pt-1 pb-3.5 text-ink-muted tabular-nums sm:px-6 sm:py-3.5 sm:text-right">
                {step.phase <= builtPhase && step.area in routes ? (
                  <Link
                    to={routes[step.area as keyof typeof routes]}
                    className="inline-flex min-h-11 items-center font-semibold text-ink underline decoration-rule hover:decoration-ink sm:min-h-0"
                  >
                    {t(`overview.path.open.${step.area}`)}
                  </Link>
                ) : (
                  t('nav.arrivesIn', { phase: step.phase })
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  )
}
