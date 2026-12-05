import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { PageHeading, ReadOnlyNote } from '@/components/PageHeading'
import { useCurrentAdmin } from '@/features/auth'
import { useSecurityPolicy } from '../api/securityQueries'
import { canManageSecurity } from '../model/policy'
import { PolicySheet } from './PolicySheet'
import { SigningKeysSheet } from './SigningKeysSheet'

export function SecurityPage() {
  const { t } = useTranslation()
  const policy = useSecurityPolicy()
  const admin = useCurrentAdmin()
  const canEdit = canManageSecurity(admin.data?.roles ?? [])

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8">
      <PageHeading title={t('security.title')} lede={t('security.lede')} />
      {!canEdit && admin.data && <ReadOnlyNote>{t('security.readOnly')}</ReadOnlyNote>}
      {policy.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('security.loading')}
        </p>
      ) : policy.isError ? (
        <Alert>{t('security.errors.load')}</Alert>
      ) : (
        <PolicySheet
          key={policy.data.revision}
          saved={policy.data}
          canEdit={canEdit}
          onReload={() => void policy.refetch()}
        />
      )}
      <SigningKeysSheet canEdit={canEdit} />
    </div>
  )
}
