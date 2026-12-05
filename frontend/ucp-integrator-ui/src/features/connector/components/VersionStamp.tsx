import { useTranslation } from 'react-i18next'
import { Stamp, type StampTone } from '@/components/Stamp'
import type { VersionStatus } from '../api/connectorApi'

type VersionState = { status: VersionStatus; isActive: boolean; hasProblems?: boolean }

export function versionStamp({ status, isActive, hasProblems }: VersionState): { tone: StampTone; key: string } {
  if (status === 'published') return isActive ? { tone: 'cleared', key: 'live' } : { tone: 'void', key: 'superseded' }
  if (hasProblems) return { tone: 'refused', key: 'problems' }
  return status === 'tested' ? { tone: 'pending', key: 'tested' } : { tone: 'void', key: 'draft' }
}

export function VersionStamp(state: VersionState) {
  const { t } = useTranslation()
  const { tone, key } = versionStamp(state)
  return <Stamp tone={tone}>{t(`connector.stamps.${key}`)}</Stamp>
}

const stages = ['draft', 'tested', 'published'] as const

/** The version's fixed path, draft → tested → published, filled up to where it has got. */
export function StageStrip({ status }: { status: VersionStatus }) {
  const { t } = useTranslation()
  const reached = stages.indexOf(status)

  return (
    <ol aria-label={t('connector.stages.label')} className="grid w-full max-w-md grid-cols-3 gap-1">
      {stages.map((stage, index) => {
        const done = index <= reached
        return (
          <li key={stage} className="flex flex-col gap-1.5">
            <span
              aria-hidden
              className={`h-1.5 border ${done ? 'border-navy-900 bg-navy-900' : 'border-dashed border-void'}`}
            />
            <span className={`text-xs ${done ? 'font-semibold text-ink' : 'text-ink-muted'}`}>
              {t(`connector.stages.${stage}`)}
              <span className="sr-only">: {t(done ? 'connector.stages.reached' : 'connector.stages.notReached')}</span>
            </span>
          </li>
        )
      })}
    </ol>
  )
}
