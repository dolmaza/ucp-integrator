import { useTranslation } from 'react-i18next'
import { useWorkspace } from '../workspace'
import { OperationEditor } from './OperationEditor'
import { OperationList } from './OperationList'

export function OperationsTab() {
  const { t } = useTranslation()
  const { contracts, search } = useWorkspace()
  const contract = contracts.find((c) => c.key === search.op) ?? contracts[0]
  if (!contract) return null

  return (
    <div className="grid items-start gap-6 lg:grid-cols-[16rem_minmax(0,1fr)]">
      <div className="relative border border-rule bg-sheet lg:sticky lg:top-20 lg:max-h-[calc(100dvh-6rem)] lg:overflow-y-auto">
        <details className="group lg:hidden">
          <summary className="flex min-h-11 cursor-pointer items-center justify-between px-4 text-sm font-semibold">
            {t('connector.operations.all', { count: contracts.length })}
            <span className="font-mono text-xs font-normal text-ink-muted">{contract.key}</span>
          </summary>
          <div className="border-t border-rule-soft">
            <OperationList selected={contract.key} />
          </div>
        </details>
        <div className="hidden lg:block">
          <OperationList selected={contract.key} />
        </div>
      </div>
      <OperationEditor key={contract.key} contract={contract} />
    </div>
  )
}
