import { useTranslation } from 'react-i18next'

const stages = ['draft', 'tested', 'published'] as const

/** The connector's fixed path, draft → tested → published. Phase 1 has no connector, so no stage is reached. */
export function StageStrip() {
  const { t } = useTranslation()

  return (
    <ol aria-label={t('overview.stages.label')} className="grid grid-cols-3 gap-1">
      {stages.map((stage) => (
        <li key={stage} className="flex flex-col gap-1.5">
          <span aria-hidden className="h-1.5 border border-dashed border-void" />
          <span className="text-xs text-ink-muted">
            {t(`overview.stages.${stage}`)}
            <span className="sr-only">: {t('overview.stages.notReached')}</span>
          </span>
        </li>
      ))}
    </ol>
  )
}
