import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Stamp } from '@/components/Stamp'
import type { OperationContract, TestResult } from '../../api/connectorApi'
import { useRunTest, useSaveDraft } from '../../api/connectorQueries'
import { actionErrorKey } from '../../model/errors'
import { jsonDiff } from '../../model/jsonDiff'
import { latestResults, previousResult } from '../../model/operations'
import { ChangeList } from '../parts/ChangeList'
import { CodeArea } from '@/components/Fields'
import { JsonTree } from '../parts/JsonTree'
import { Sheet } from '@/components/Sheet'
import { sectionId } from './sections'
import { useWorkspace } from '../workspace'

type TestPanelProps = { contract: OperationContract }

/**
 * Runs one operation against the real platform and shows what came back: the verdict, what changed
 * in the canonical output since the previous run, and the HTTP exchange behind it (secrets masked).
 */
export function TestPanel({ contract }: TestPanelProps) {
  const { t } = useTranslation()
  const { version, definition, setDefinition, dirty, clearEdits, editable, runs } = useWorkspace()
  const save = useSaveDraft()
  const test = useRunTest()
  const [error, setError] = useState<string | null>(null)
  const latest = latestResults(runs, version.definitionRevision).get(contract.key)
  const previous = previousResult(runs, contract.key)
  const sampleInput = definition.sampleInputs?.[contract.key] ?? contract.defaultSampleInput

  async function run() {
    setError(null)
    try {
      if (dirty) {
        await save.mutateAsync({ number: version.number, revision: version.definitionRevision, definition })
        clearEdits()
      }
      await test.mutateAsync({ number: version.number, operationKey: contract.key })
    } catch (failure) {
      setError(t(actionErrorKey(failure)))
    }
  }

  return (
    <Sheet
      flush
      id={sectionId('test')}
      level={3}
      title={t('connector.test.title')}
      intro={contract.changesPlatformState ? t('connector.test.changesState') : t('connector.test.readOnlyCall')}
      actions={
        editable && (
          <Button onClick={run} disabled={test.isPending || save.isPending}>
            {test.isPending
              ? t('connector.test.running')
              : t(dirty ? 'connector.test.saveAndRun' : 'connector.test.run')}
          </Button>
        )
      }
    >
      <div className="flex flex-col gap-5 px-5 py-5 sm:px-6">
        <CodeArea
          label={t('connector.test.input')}
          hint={t('connector.test.inputHint', { result: contract.resultName })}
          rows={3}
          value={sampleInput}
          readOnly={!editable}
          onChange={(event) =>
            setDefinition((current) => ({
              ...current,
              sampleInputs: { ...current.sampleInputs, [contract.key]: event.target.value },
            }))
          }
        />
        {error && <Alert>{error}</Alert>}
        <div role="status" aria-live="polite">
          {latest ? (
            <ResultView result={latest.result} previous={previous} stale={latest.stale} />
          ) : (
            <p className="text-sm text-ink-muted">{t('connector.test.never')}</p>
          )}
        </div>
      </div>
    </Sheet>
  )
}

function ResultView({
  result,
  previous,
  stale,
}: {
  result: TestResult
  previous: TestResult | undefined
  stale: boolean
}) {
  const { t } = useTranslation()
  const changes = previous ? jsonDiff(previous.output ?? null, result.output ?? null) : []
  const exchange = result.exchange

  return (
    <div className="flex flex-col gap-5">
      <div className="flex flex-wrap items-center gap-x-5 gap-y-3">
        <Stamp tone={result.passed ? 'cleared' : 'refused'}>
          {t(result.passed ? 'connector.test.passed' : 'connector.test.failed')}
        </Stamp>
        <span className="text-sm text-ink-muted tabular-nums">
          {t('connector.test.duration', { ms: result.durationMs })}
        </span>
        {exchange?.response && <span className="font-mono text-sm tabular-nums">HTTP {exchange.response.status}</span>}
        {stale && <span className="text-sm text-pending">{t('connector.test.stale')}</span>}
      </div>

      {result.failure && (
        <div className="border border-refused bg-refused-wash px-3.5 py-3 text-sm text-refused">
          <p className="font-semibold">
            {t(`connector.test.stages.${result.failure.stage}`)}{' '}
            <span className="font-mono text-xs font-normal">{result.failure.code}</span>
          </p>
          <p className="mt-1 text-pretty">{result.failure.message}</p>
        </div>
      )}

      {previous && (
        <div>
          <h4 className="text-sm font-bold">{t('connector.test.diffTitle')}</h4>
          <ChangeList changes={changes} empty={t('connector.test.noDiff')} className="mt-2" />
        </div>
      )}

      {result.output !== null && result.output !== undefined && (
        <details className="group border border-rule-soft">
          <summary className="flex min-h-11 cursor-pointer items-center px-3 text-sm font-semibold">
            {t('connector.test.output')}
          </summary>
          <JsonTree
            value={result.output}
            label={t('connector.test.output')}
            bare
            className="max-h-[32rem] border-t border-rule-soft"
          />
        </details>
      )}

      {exchange && (
        <details className="border border-rule-soft">
          <summary className="flex min-h-11 cursor-pointer items-center px-3 text-sm font-semibold">
            {t('connector.test.trace')}
          </summary>
          <div className="flex flex-col gap-3 px-3 pb-3 font-mono text-xs">
            <TraceBlock
              title={`${exchange.request.method} ${exchange.request.url}`}
              headers={exchange.request.headers}
              body={exchange.request.body}
            />
            {exchange.response ? (
              <TraceBlock
                title={`HTTP ${exchange.response.status}`}
                headers={exchange.response.headers}
                body={exchange.response.body}
                truncated={exchange.response.bodyTruncated}
              />
            ) : (
              <p className="text-ink-muted">{t('connector.test.noResponse')}</p>
            )}
          </div>
        </details>
      )}
    </div>
  )
}

function TraceBlock({
  title,
  headers,
  body,
  truncated,
}: {
  title: string
  headers: Record<string, string>
  body: string | null
  truncated?: boolean
}) {
  const { t } = useTranslation()
  return (
    <div className="border border-rule-soft bg-paper">
      <p className="px-3 py-2 font-semibold break-all">{title}</p>
      {Object.keys(headers).length > 0 && (
        <dl className="grid grid-cols-[minmax(0,auto)_minmax(0,1fr)] gap-x-3 border-t border-rule-soft px-3 py-2">
          {Object.entries(headers).map(([name, value]) => (
            <div key={name} className="contents">
              <dt className="text-ink-muted">{name}</dt>
              <dd className="break-all">{value}</dd>
            </div>
          ))}
        </dl>
      )}
      {body && (
        <pre className="max-h-80 overflow-auto border-t border-rule-soft px-3 py-2 whitespace-pre-wrap break-all">
          {pretty(body)}
        </pre>
      )}
      {truncated && <p className="px-3 pb-2 text-pending">{t('connector.test.truncated')}</p>}
    </div>
  )
}

function pretty(body: string) {
  try {
    return JSON.stringify(JSON.parse(body), null, 2)
  } catch {
    return body
  }
}
