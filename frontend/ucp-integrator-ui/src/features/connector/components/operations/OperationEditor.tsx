import { useTranslation } from 'react-i18next'
import { Button } from '@/components/Button'
import { Stamp } from '@/components/Stamp'
import type { OperationContract, OperationDefinition } from '../../api/connectorApi'
import type { FieldMapping, SchemaNode } from '../../model/mapping'
import { latestResults, parseBody, problemsOf } from '../../model/operations'
import { ConfirmButton } from '@/components/ConfirmButton'
import { useWorkspace } from '../workspace'
import { ErrorRulesEditor } from './ErrorRulesEditor'
import { MappingEditor } from './MappingEditor'
import { RequestEditor } from './RequestEditor'
import { operationSections, sectionId, type OperationSection } from './sections'
import { TestPanel } from './TestPanel'

/** One line of the declaration: the request, the response mapping, the error rules and the test. */
export function OperationEditor({ contract }: { contract: OperationContract }) {
  const { t } = useTranslation()
  const { definition, setDefinition, editable, version, runs } = useWorkspace()
  const operation = definition.operations?.[contract.key]
  const problems = problemsOf(version, contract.key)
  const latest = latestResults(runs, version.definitionRevision).get(contract.key)
  const sample = parseBody(latest?.result.exchange?.response?.body)

  const write = (next: OperationDefinition | undefined) =>
    setDefinition((current) => {
      const others = Object.entries(current.operations ?? {}).filter(([key]) => key !== contract.key)
      return { ...current, operations: Object.fromEntries(next ? [...others, [contract.key, next]] : others) }
    })
  const patch = (change: Partial<OperationDefinition>) => operation && write({ ...operation, ...change })

  const jump = (section: OperationSection) => {
    const target = document.getElementById(sectionId(section))
    target?.scrollIntoView({ behavior: 'smooth', block: 'start' })
    target?.querySelector<HTMLElement>('h3')?.focus({ preventScroll: true })
  }

  return (
    <article aria-labelledby="operation-title" className="flex min-w-0 flex-col">
      <header className="z-[5] border-b border-rule bg-sheet lg:sticky lg:top-16">
        <div className="flex flex-wrap items-start justify-between gap-x-6 gap-y-3 px-5 pt-4 pb-3 sm:px-6">
          <div className="min-w-0">
            <h2 id="operation-title" className="font-mono text-xl font-semibold break-all">
              {contract.key}
            </h2>
            <p className="mt-1 text-sm text-pretty text-ink-muted">
              {t(`connector.ports.${contract.port}`)} ·{' '}
              {t(contract.required ? 'connector.capabilities.required' : 'connector.capabilities.optional')} ·{' '}
              {t('connector.operations.resultName')} <code className="font-mono text-ink">{contract.resultName}</code>
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
            {latest &&
              (latest.stale ? (
                <span className="text-sm text-pending">{t('connector.operations.verdictStale')}</span>
              ) : (
                <Stamp tone={latest.result.passed ? 'cleared' : 'refused'}>
                  {t(latest.result.passed ? 'connector.test.passed' : 'connector.test.failed')}
                </Stamp>
              ))}
            {operation && editable && (
              <ConfirmButton
                label={t('connector.operations.unmap')}
                question={t('connector.operations.unmapQuestion', { key: contract.key })}
                confirmLabel={t('connector.operations.unmapConfirm')}
                tone="danger"
                onConfirm={() => write(undefined)}
              />
            )}
          </div>
        </div>
        {operation && (
          <nav
            aria-label={t('connector.operations.sections')}
            className="relative flex overflow-x-auto px-3 pb-1 sm:px-4"
          >
            {operationSections.map((section) => (
              <button
                key={section}
                type="button"
                onClick={() => jump(section)}
                className="min-h-11 shrink-0 px-2 text-sm font-semibold text-ink-muted underline decoration-transparent underline-offset-4 transition-colors duration-150 hover:text-ink hover:decoration-ink"
              >
                {t(`connector.operations.section.${section}`)}
              </button>
            ))}
            {/* Scroll containers drop their end padding: this keeps the last link off the edge. */}
            <span aria-hidden className="w-3 shrink-0" />
          </nav>
        )}
      </header>

      {problems.length > 0 && (
        <div className="border-b border-rule px-5 py-4 sm:px-6">
          <div role="alert" className="border border-refused bg-refused-wash px-4 py-3 text-sm text-refused">
            <p className="font-semibold">{t('connector.operations.problems', { count: problems.length })}</p>
            <ul className="mt-2 flex flex-col gap-1.5">
              {problems.map((problem) => (
                <li key={`${problem.location}:${problem.message}`}>
                  <code className="font-mono text-xs break-all">{problem.location}</code>
                  <span className="block text-pretty">{problem.message}</span>
                </li>
              ))}
            </ul>
          </div>
        </div>
      )}

      {operation ? (
        <>
          <RequestEditor operation={operation} onChange={patch} readOnly={!editable} />
          <MappingEditor
            schema={contract.outputSchema as SchemaNode}
            response={operation.response as FieldMapping}
            onChange={(response) => patch({ response: response as OperationDefinition['response'] })}
            readOnly={!editable}
            sample={sample}
          />
          <ErrorRulesEditor
            rules={operation.errors ?? []}
            onChange={(errors) => patch({ errors })}
            readOnly={!editable}
          />
          <TestPanel contract={contract} />
        </>
      ) : (
        <div className="px-5 py-6 sm:px-6">
          <p className="max-w-[70ch] text-sm text-pretty">
            {t(contract.required ? 'connector.operations.unmappedRequired' : 'connector.operations.unmapped')}
          </p>
          {editable && (
            <Button className="mt-4" onClick={() => write({ method: 'GET', path: '/', response: {}, errors: [] })}>
              {t('connector.operations.map')}
            </Button>
          )}
        </div>
      )}
    </article>
  )
}
