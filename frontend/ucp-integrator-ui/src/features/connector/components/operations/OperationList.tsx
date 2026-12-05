import { Link } from '@tanstack/react-router'
import { Check, Circle, CircleAlert, CircleDashed, PencilLine, X } from 'lucide-react'
import { jsonDiff } from '../../model/jsonDiff'
import { useTranslation } from 'react-i18next'
import { byPort, latestResults, problemsOf } from '../../model/operations'
import { useWorkspace } from '../workspace'

type OperationState = 'edited' | 'unmapped' | 'problems' | 'passed' | 'failed' | 'stale' | 'untested'

const states = {
  edited: { icon: PencilLine, ink: 'text-pending' },
  unmapped: { icon: CircleDashed, ink: 'text-ink-muted' },
  problems: { icon: CircleAlert, ink: 'text-refused' },
  passed: { icon: Check, ink: 'text-cleared' },
  failed: { icon: X, ink: 'text-refused' },
  stale: { icon: Circle, ink: 'text-pending' },
  untested: { icon: Circle, ink: 'text-ink-muted' },
} as const

/** The declaration's numbered lines: every canonical operation by port, each with its latest verdict. */
export function OperationList({ selected }: { selected: string }) {
  const { t } = useTranslation()
  const { contracts, definition, version, runs, search } = useWorkspace()
  const latest = latestResults(runs, version.definitionRevision)

  function stateOf(key: string): OperationState {
    const edited = definition.operations?.[key]
    const saved = version.definition.operations?.[key]
    if (edited !== saved && jsonDiff(saved ?? null, edited ?? null).length > 0) return 'edited'
    if (!edited) return 'unmapped'
    if (problemsOf(version, key).length > 0) return 'problems'
    const result = latest.get(key)
    if (!result) return 'untested'
    if (result.stale) return 'stale'
    return result.result.passed ? 'passed' : 'failed'
  }

  return (
    <nav aria-label={t('connector.operations.listLabel')}>
      {byPort(contracts).map((group) => (
        <div key={group.port} className="border-b border-rule-soft last:border-0">
          <h3 className="px-5 pt-4 pb-1 text-xs font-bold text-ink-muted">{t(`connector.ports.${group.port}`)}</h3>
          <ul className="pb-2">
            {group.operations.map((contract) => {
              const state = stateOf(contract.key)
              const { icon: Icon, ink } = states[state]
              const active = contract.key === selected
              return (
                <li key={contract.key}>
                  <Link
                    to="/connector"
                    search={{ ...search, tab: 'operations', op: contract.key }}
                    aria-current={active ? 'page' : undefined}
                    className={`flex min-h-11 items-center gap-2.5 px-5 py-1.5 text-sm transition-colors duration-150 ${
                      active ? 'bg-navy-900 text-white' : 'hover:bg-paper'
                    }`}
                  >
                    <Icon aria-hidden className={`size-4 shrink-0 ${active ? 'text-white' : ink}`} strokeWidth={2.25} />
                    <span className="min-w-0 flex-1 truncate font-mono text-xs">{contract.key}</span>
                    {contract.required && (
                      <span aria-hidden className={`text-xs ${active ? 'text-navy-200' : 'text-ink-muted'}`}>
                        {t('connector.operations.requiredMark')}
                      </span>
                    )}
                    <span className="sr-only">
                      {contract.required ? `${t('connector.capabilities.required')}, ` : ''}
                      {t(`connector.operations.state.${state}`)}
                    </span>
                  </Link>
                </li>
              )
            })}
          </ul>
        </div>
      ))}
    </nav>
  )
}
