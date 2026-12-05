import { ChevronDown } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { useWorkspace } from '../workspace'
import { OperationEditor } from './OperationEditor'
import { OperationList } from './OperationList'

/**
 * One ruled declaration: the operations as a column of numbered lines, and the open line beside it.
 * On phones the column folds into a disclosure above the line.
 */
export function OperationsTab() {
  const { t } = useTranslation()
  const { contracts, search } = useWorkspace()
  const contract = contracts.find((c) => c.key === search.op) ?? contracts[0]
  if (!contract) return null

  return (
    <div className="grid items-start border border-rule bg-sheet lg:grid-cols-[16rem_minmax(0,1fr)]">
      <div className="relative min-w-0 self-stretch border-b border-rule lg:border-r lg:border-b-0">
        <details className="group lg:hidden">
          <summary className="flex min-h-11 cursor-pointer list-none items-center justify-between gap-3 px-5 py-2 text-sm font-semibold sm:px-6 [&::-webkit-details-marker]:hidden">
            <span className="shrink-0">{t('connector.operations.all', { count: contracts.length })}</span>
            <span className="flex min-w-0 items-center gap-2">
              <span className="truncate font-mono text-xs font-normal text-ink-muted">{contract.key}</span>
              <ChevronDown
                aria-hidden
                className="size-4 shrink-0 transition-transform duration-150 group-open:rotate-180"
                strokeWidth={2}
              />
            </span>
          </summary>
          <div className="border-t border-rule-soft">
            <OperationList selected={contract.key} />
          </div>
        </details>
        <div className="relative hidden lg:sticky lg:top-16 lg:block lg:max-h-[calc(100dvh-4rem)] lg:overflow-y-auto">
          <OperationList selected={contract.key} />
        </div>
      </div>
      <OperationEditor key={contract.key} contract={contract} />
    </div>
  )
}
