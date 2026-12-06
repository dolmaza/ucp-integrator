import { useTranslation } from 'react-i18next'
import { AlertsSheet } from './AlertsSheet'
import { ConnectorStatus } from './ConnectorStatus'
import { GatewayStatus } from './GatewayStatus'
import { SetupPath } from './SetupPath'

export function OverviewPage() {
  const { t } = useTranslation()

  return (
    <div className="mx-auto flex w-full max-w-6xl flex-col gap-8">
      <div>
        <h1 className="text-2xl font-extrabold text-balance [font-stretch:85%]">{t('overview.title')}</h1>
        <p className="mt-2 max-w-[70ch] text-base text-pretty text-ink-muted">{t('overview.lede')}</p>
      </div>

      <section aria-labelledby="status-title" className="border border-rule bg-sheet">
        <h2 id="status-title" className="border-b-2 border-dashed border-rule px-5 py-4 text-base font-bold sm:px-6">
          {t('overview.status.title')}
        </h2>
        <ul className="grid divide-y divide-rule-soft md:grid-cols-3 md:divide-x md:divide-y-0">
          <GatewayStatus />
          <ConnectorStatus />
        </ul>
      </section>

      <AlertsSheet />

      <SetupPath />
    </div>
  )
}
