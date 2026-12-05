import { Check, Minus } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import type { Manifest, OperationContract } from '../../api/connectorApi'
import { paymentPaths } from '../../model/operations'
import { Sheet } from '@/components/Sheet'

const levelInk = {
  full: 'border-cleared text-cleared',
  partial: 'border-pending text-pending',
  none: 'border-void text-void',
} as const

type CapabilityMatrixProps = {
  manifest: Manifest
  contracts: readonly OperationContract[]
  title: string
  intro: string
}

/** What a version lets agents do: each port's coverage, the required operations still missing, and the payment paths. */
export function CapabilityMatrix({ manifest, contracts, title, intro }: CapabilityMatrixProps) {
  const { t } = useTranslation()

  return (
    <Sheet title={title} intro={intro}>
      <table className="w-full border-collapse text-sm">
        <thead className="sr-only md:not-sr-only">
          <tr className="border-b border-rule-soft text-left text-xs text-ink-muted">
            <th scope="col" className="w-[30%] px-5 py-2.5 font-semibold sm:px-6">
              {t('connector.capabilities.port')}
            </th>
            <th scope="col" className="w-32 px-2 py-2.5 font-semibold">
              {t('connector.capabilities.coverage')}
            </th>
            <th scope="col" className="w-24 px-2 py-2.5 text-right font-semibold">
              {t('connector.capabilities.mapped')}
            </th>
            <th scope="col" className="py-2.5 pr-5 pl-10 font-semibold sm:pr-6">
              {t('connector.capabilities.missing')}
            </th>
          </tr>
        </thead>
        <tbody>
          {manifest.ports.map((port) => {
            const total = contracts.filter((contract) => contract.port === port.port).length
            return (
              <tr
                key={port.port}
                className="grid grid-cols-[1fr_auto] gap-x-3 gap-y-1 border-b border-rule-soft px-5 py-3.5 last:border-0 sm:px-6 md:table-row md:p-0"
              >
                <th scope="row" className="text-left font-semibold md:px-6 md:py-3.5">
                  {t(`connector.ports.${port.port}`)}
                  <span className="block text-xs font-normal text-ink-muted">
                    {t(port.required ? 'connector.capabilities.required' : 'connector.capabilities.optional')}
                  </span>
                </th>
                <td className="md:px-2 md:py-3.5">
                  <span
                    className={`caps inline-block border px-2 py-0.5 text-xs font-bold tracking-[0.06em] uppercase ${levelInk[port.level]}`}
                  >
                    {t(`connector.levels.${port.level}`)}
                  </span>
                </td>
                <td className="col-span-2 text-ink-muted tabular-nums md:px-2 md:py-3.5 md:text-right">
                  <span aria-hidden className="md:hidden">
                    {t('connector.capabilities.mapped')}:{' '}
                  </span>
                  {t('connector.capabilities.ofTotal', { mapped: port.operations.length, total })}
                </td>
                <td className="col-span-2 md:py-3.5 md:pr-6 md:pl-10">
                  <span aria-hidden className="text-ink-muted md:hidden">
                    {t('connector.capabilities.missing')}:{' '}
                  </span>
                  {port.missingOperations.length === 0 ? (
                    <span className="text-ink-muted">{t('connector.common.none')}</span>
                  ) : (
                    <span className={`font-mono text-xs ${port.required ? 'text-refused' : 'text-ink-muted'}`}>
                      {port.missingOperations.join(', ')}
                    </span>
                  )}
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>

      <div aria-hidden className="border-t-2 border-dashed border-rule" />
      <div className="px-5 py-4 sm:px-6">
        <h3 className="text-sm font-bold">{t('connector.capabilities.paymentPaths')}</h3>
        <ul className="mt-3 grid gap-2 sm:grid-cols-2 lg:grid-cols-4">
          {paymentPaths.map((path) => {
            const on = manifest.paymentPaths.includes(path)
            const Icon = on ? Check : Minus
            return (
              <li
                key={path}
                className={`flex items-start gap-2 border px-3 py-2.5 text-sm ${on ? 'border-rule' : 'border-dashed border-rule text-ink-muted'}`}
              >
                <Icon aria-hidden className={`mt-0.5 size-4 shrink-0 ${on ? 'text-cleared' : ''}`} strokeWidth={2.25} />
                <span>
                  <span className="font-semibold">{t(`connector.payments.${path}`)}</span>
                  <span className="sr-only">
                    : {t(on ? 'connector.capabilities.supported' : 'connector.capabilities.notSupported')}
                  </span>
                  <span className="block text-xs text-ink-muted">{t(`connector.payments.${path}Detail`)}</span>
                </span>
              </li>
            )
          })}
        </ul>
        {manifest.unsupportedPaymentPaths.length > 0 && (
          <p className="mt-3 text-sm text-refused">
            {t('connector.capabilities.unsupportedPaths', {
              paths: manifest.unsupportedPaymentPaths.map((p) => t(`connector.payments.${p}`)).join(', '),
            })}
          </p>
        )}
      </div>
    </Sheet>
  )
}
