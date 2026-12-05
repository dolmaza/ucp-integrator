import { useTranslation } from 'react-i18next'
import type { Manifest } from '../api/connectorApi'
import { useVersion } from '../api/connectorQueries'
import { jsonDiff } from '../model/jsonDiff'
import { ChangeList } from './parts/ChangeList'
import { useWorkspace } from './workspace'

/**
 * What publishing the open version changes for agents, measured against the live version: the
 * capability shifts first (what agents notice), then the definition lines behind them.
 */
export function PublishSummary() {
  const { t } = useTranslation()
  const { connector, version } = useWorkspace()
  const liveNumber = connector.activeVersion
  const live = useVersion(liveNumber)

  if (liveNumber === null) return <p className="text-pretty">{t('connector.publish.first')}</p>
  if (live.isError) return <p className="text-refused">{t('connector.errors.load')}</p>
  if (!live.data) return <p className="text-ink-muted">{t('connector.common.loading')}</p>

  const changes = jsonDiff(live.data.definition, version.definition)
  const shifts = capabilityShifts(live.data.manifest, version.manifest)

  return (
    <div className="flex flex-col gap-2">
      <p className="text-pretty">
        {changes.length === 0
          ? t('connector.publish.noChanges', { live: liveNumber })
          : t('connector.publish.changes', { count: changes.length, live: liveNumber })}{' '}
        {shifts.length === 0 && t('connector.publish.capabilitiesSame')}
      </p>
      {shifts.length > 0 && (
        <ul className="flex flex-col gap-1">
          {shifts.map((shift) => (
            <li key={shift.key}>
              <span className="font-semibold">{t(shift.label)}</span>{' '}
              <span className="text-ink-muted">
                {t(shift.from)} → {t(shift.to)}
              </span>
            </li>
          ))}
        </ul>
      )}
      {changes.length > 0 && (
        <details className="group">
          <summary className="inline-flex min-h-11 cursor-pointer items-center font-semibold underline decoration-rule hover:decoration-ink">
            {t('connector.publish.showChanges')}
          </summary>
          <ChangeList changes={changes} empty="" className="max-h-64 overflow-auto bg-sheet" />
        </details>
      )}
    </div>
  )
}

type Shift = { key: string; label: string; from: string; to: string }

function capabilityShifts(before: Manifest, after: Manifest): Shift[] {
  const ports: Shift[] = after.ports.flatMap((port) => {
    const was = before.ports.find((p) => p.port === port.port)?.level ?? 'none'
    return was === port.level
      ? []
      : [
          {
            key: port.port,
            label: `connector.ports.${port.port}`,
            from: `connector.levels.${was}`,
            to: `connector.levels.${port.level}`,
          },
        ]
  })
  const paths = new Set([...before.paymentPaths, ...after.paymentPaths])
  const payments: Shift[] = [...paths].flatMap((path) => {
    const was = before.paymentPaths.includes(path)
    const is = after.paymentPaths.includes(path)
    return was === is
      ? []
      : [
          {
            key: path,
            label: `connector.payments.${path}`,
            from: was ? 'connector.capabilities.supported' : 'connector.capabilities.notSupported',
            to: is ? 'connector.capabilities.supported' : 'connector.capabilities.notSupported',
          },
        ]
  })
  return [...ports, ...payments]
}
