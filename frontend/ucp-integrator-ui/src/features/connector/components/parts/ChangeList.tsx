import { useTranslation } from 'react-i18next'
import { showValue, type Change } from '../../model/jsonDiff'

const shown = 200

const marks = {
  added: { sign: '+', ink: 'text-cleared' },
  removed: { sign: '−', ink: 'text-refused' },
  changed: { sign: '~', ink: 'text-pending' },
} as const

/** A diff as a ruled ledger: one line per changed path, with what it was and what it is now. */
export function ChangeList({
  changes,
  empty,
  className = '',
}: {
  changes: readonly Change[]
  empty: string
  className?: string
}) {
  const { t } = useTranslation()
  if (changes.length === 0) return <p className={`text-sm text-ink-muted ${className}`}>{empty}</p>

  return (
    <div className={className}>
      <ul className="border border-rule-soft font-mono text-xs">
        {changes.slice(0, shown).map((change) => {
          const mark = marks[change.kind]
          return (
            <li
              key={`${change.kind}:${change.path}`}
              className="grid grid-cols-[1.5rem_minmax(0,1fr)] border-b border-rule-soft last:border-0"
            >
              <span aria-hidden className={`py-2 text-center font-bold ${mark.ink}`}>
                {mark.sign}
              </span>
              <div className="min-w-0 py-2 pr-3">
                <span className="sr-only">{t(`connector.diff.${change.kind}`)} </span>
                <span className="font-semibold break-all">{change.path}</span>
                {change.kind !== 'added' && (
                  <span className="block break-all text-refused">
                    <span className="sr-only">{t('connector.diff.was')} </span>
                    <del>{showValue(change.before)}</del>
                  </span>
                )}
                {change.kind !== 'removed' && (
                  <span className="block break-all text-cleared">
                    <span className="sr-only">{t('connector.diff.now')} </span>
                    <ins className="no-underline">{showValue(change.after)}</ins>
                  </span>
                )}
              </div>
            </li>
          )
        })}
      </ul>
      {changes.length > shown && (
        <p className="mt-2 text-xs text-ink-muted">
          {t('connector.common.moreItems', { count: changes.length - shown })}
        </p>
      )}
    </div>
  )
}
