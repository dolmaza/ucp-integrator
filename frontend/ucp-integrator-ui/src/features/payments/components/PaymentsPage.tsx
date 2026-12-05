import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { PageHeading, ReadOnlyNote } from '@/components/PageHeading'
import { useCurrentAdmin } from '@/features/auth'
import { usePaymentSettings } from '../api/paymentsQueries'
import { canManagePayments } from '../model/payments'
import { PaymentsForm } from './PaymentsForm'

export function PaymentsPage() {
  const { t } = useTranslation()
  const settings = usePaymentSettings()
  const admin = useCurrentAdmin()
  const canEdit = canManagePayments(admin.data?.roles ?? [])

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8">
      <PageHeading title={t('payments.title')} lede={t('payments.lede')} />
      {!canEdit && admin.data && <ReadOnlyNote>{t('payments.readOnly')}</ReadOnlyNote>}
      {settings.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('payments.loading')}
        </p>
      ) : settings.isError ? (
        <Alert>{t('payments.errors.load')}</Alert>
      ) : (
        <PaymentsForm
          key={settings.data.revision}
          saved={settings.data}
          canEdit={canEdit}
          onReload={() => void settings.refetch()}
        />
      )}
    </div>
  )
}
