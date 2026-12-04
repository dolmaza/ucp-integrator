import { useTranslation } from 'react-i18next'
import { useVersion } from '../../api/connectorQueries'
import { jsonDiff } from '../../model/jsonDiff'
import { ChangeList } from '../parts/ChangeList'

/** What changed in the definition between two versions, path by path. */
export function VersionDiff({ from, to }: { from: number; to: number }) {
  const { t } = useTranslation()
  const before = useVersion(from)
  const after = useVersion(to)

  if (before.isError || after.isError) {
    return <p className="px-5 py-4 text-sm text-refused sm:px-6">{t('connector.errors.load')}</p>
  }
  if (!before.data || !after.data) {
    return (
      <p role="status" className="px-5 py-4 text-sm text-ink-muted sm:px-6">
        {t('connector.common.loading')}
      </p>
    )
  }

  const changes = jsonDiff(before.data.definition, after.data.definition)
  return (
    <div className="px-5 py-4 sm:px-6">
      <h3 className="text-sm font-bold">{t('connector.versions.diffTitle', { from, to, count: changes.length })}</h3>
      <ChangeList changes={changes} empty={t('connector.versions.noChanges')} className="mt-3" />
    </div>
  )
}
