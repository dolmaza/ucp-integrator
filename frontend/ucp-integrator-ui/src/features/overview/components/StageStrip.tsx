import { useTranslation } from 'react-i18next'

const stages = ['draft', 'tested', 'published'] as const

/** The connector's fixed path, draft → tested → published, filled up to the furthest stage reached. */
export function StageStrip({ reached }: { reached: (typeof stages)[number] | null }) {
  const { t } = useTranslation()
  const furthest = reached === null ? -1 : stages.indexOf(reached)

  return (
    <ol aria-label={t('overview.stages.label')} className="grid grid-cols-3 gap-1">
      {stages.map((stage, index) => {
        const done = index <= furthest
        return (
          <li key={stage} className="flex flex-col gap-1.5">
            <span
              aria-hidden
              className={`h-1.5 border ${done ? 'border-navy-900 bg-navy-900' : 'border-dashed border-void'}`}
            />
            <span className={`text-xs ${done ? 'font-semibold text-ink' : 'text-ink-muted'}`}>
              {t(`overview.stages.${stage}`)}
              <span className="sr-only">: {t(done ? 'overview.stages.reached' : 'overview.stages.notReached')}</span>
            </span>
          </li>
        )
      })}
    </ol>
  )
}
