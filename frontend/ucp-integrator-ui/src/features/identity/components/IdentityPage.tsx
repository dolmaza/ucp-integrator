import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { PageHeading, ReadOnlyNote } from '@/components/PageHeading'
import { useCurrentAdmin } from '@/features/auth'
import { useIdentitySettings } from '../api/identityQueries'
import { canManageIdentity } from '../model/identity'
import { ClientsSheet } from './ClientsSheet'
import { LinksSheet } from './LinksSheet'
import { ReadinessSheet } from './ReadinessSheet'
import { SettingsSheet } from './SettingsSheet'
import { SmsSheet } from './SmsSheet'

export function IdentityPage() {
  const { t } = useTranslation()
  const settings = useIdentitySettings()
  const admin = useCurrentAdmin()
  const canEdit = canManageIdentity(admin.data?.roles ?? [])

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8">
      <PageHeading title={t('identity.title')} lede={t('identity.lede')} />
      {!canEdit && admin.data && <ReadOnlyNote>{t('identity.readOnly')}</ReadOnlyNote>}
      {settings.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('identity.loading')}
        </p>
      ) : settings.isError ? (
        <Alert>{t('identity.errors.load')}</Alert>
      ) : (
        <>
          <ReadinessSheet settings={settings.data} />
          <SettingsSheet
            key={settings.data.revision}
            saved={settings.data}
            canEdit={canEdit}
            onReload={() => void settings.refetch()}
          />
          <SmsSheet settings={settings.data} canEdit={canEdit} />
        </>
      )}
      <ClientsSheet canEdit={canEdit} />
      <LinksSheet canEdit={canEdit} />
    </div>
  )
}
