import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { PageHeading, ReadOnlyNote } from '@/components/PageHeading'
import { useCurrentAdmin } from '@/features/auth'
import { useAgents } from '../api/agentsQueries'
import { canManageAgents, waiting } from '../model/agents'
import { RegistrySheet } from './RegistrySheet'
import { WaitingSheet } from './WaitingSheet'

export function AgentsPage() {
  const { t } = useTranslation()
  const agents = useAgents()
  const admin = useCurrentAdmin()
  const canEdit = canManageAgents(admin.data?.roles ?? [])
  const [notice, setNotice] = useState('')

  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-8">
      <PageHeading title={t('agents.title')} lede={t('agents.lede')} />
      {agents.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('agents.loading')}
        </p>
      ) : agents.isError ? (
        <Alert>{t('agents.errors.load')}</Alert>
      ) : (
        <>
          {!canEdit && <ReadOnlyNote>{t('agents.readOnly')}</ReadOnlyNote>}
          <WaitingSheet agents={waiting(agents.data)} canEdit={canEdit} onDecided={setNotice} />
          <RegistrySheet agents={agents.data} canEdit={canEdit} />
        </>
      )}
      <p role="status" className="sr-only">
        {notice}
      </p>
    </div>
  )
}
