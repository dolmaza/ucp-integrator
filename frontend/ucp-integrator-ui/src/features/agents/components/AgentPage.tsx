import { Link } from '@tanstack/react-router'
import { ArrowLeft } from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { ConfirmButton } from '@/components/ConfirmButton'
import { ReadOnlyNote } from '@/components/PageHeading'
import { useCurrentAdmin } from '@/features/auth'
import { isApiError } from '@/shared/api/httpClient'
import type { AgentDetails } from '../api/agentsApi'
import { useAgent, useDecideAgent } from '../api/agentsQueries'
import { canManageAgents } from '../model/agents'
import { agentErrorKey } from '../model/errors'
import { AgentStamp } from './AgentStamp'
import { ApiKeysSheet } from './ApiKeysSheet'
import { RecordSheet } from './RecordSheet'

export function AgentPage({ agentId }: { agentId: string }) {
  const { t } = useTranslation()
  const agent = useAgent(agentId)

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8">
      <Link
        to="/agents"
        // A way back, not the current page: only the navigation marks where you are.
        activeOptions={{ exact: true }}
        className="inline-flex min-h-11 items-center gap-2 self-start text-sm font-semibold underline decoration-rule underline-offset-4 hover:decoration-ink"
      >
        <ArrowLeft aria-hidden className="size-4" strokeWidth={2} />
        {t('agents.record.back')}
      </Link>
      {agent.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('agents.loading')}
        </p>
      ) : agent.isError ? (
        <Alert>{t(isApiError(agent.error, 404) ? 'agents.errors.Agent_NotFound' : 'agents.errors.load')}</Alert>
      ) : (
        <AgentRecord details={agent.data} onReload={() => void agent.refetch()} />
      )}
    </div>
  )
}

function AgentRecord({ details, onReload }: { details: AgentDetails; onReload: () => void }) {
  const { t, i18n } = useTranslation()
  const admin = useCurrentAdmin()
  const canEdit = canManageAgents(admin.data?.roles ?? [])
  const decide = useDecideAgent()
  const [notice, setNotice] = useState('')
  const { agent } = details
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })

  const act = (decision: 'approve' | 'deny') =>
    decide.mutate(
      { id: agent.id, decision },
      { onSuccess: () => setNotice(t(`agents.waiting.${decision}d`, { name: agent.name })) },
    )

  return (
    <>
      <header className="flex flex-col gap-3">
        <div className="flex flex-wrap items-center gap-x-5 gap-y-3">
          <h1 className="min-w-0 text-2xl font-extrabold break-words text-balance [font-stretch:85%]">{agent.name}</h1>
          <AgentStamp status={agent.status} />
        </div>
        <p className="font-mono text-sm break-all text-ink-muted">{agent.profileUrl}</p>
        <dl className="grid gap-x-8 gap-y-2 text-sm sm:grid-cols-3">
          <Fact label={t('agents.record.origin')}>
            {agent.registeredByAdmin ? t('agents.record.registered') : t('agents.record.discovered')}
            {', '}
            <span className="tabular-nums">{dates.format(new Date(agent.createdAt))}</span>
          </Fact>
          <Fact label={t('agents.record.lastSeen')}>
            {agent.lastSeenAt ? (
              <span className="tabular-nums">{dates.format(new Date(agent.lastSeenAt))}</span>
            ) : (
              t('agents.registry.never')
            )}
          </Fact>
          <Fact label={t('agents.record.authMethod')}>
            {t(`agents.record.auth.${agent.lastAuthMethod ?? 'unknown'}`)}
          </Fact>
        </dl>
        {canEdit && (
          <div className="flex flex-wrap items-center gap-2 pt-1">
            {agent.status === 'pendingApproval' ? (
              <>
                <Button disabled={decide.isPending} onClick={() => act('approve')}>
                  {t('agents.actions.approve')}
                </Button>
                <Button variant="secondary" disabled={decide.isPending} onClick={() => act('deny')}>
                  {t('agents.actions.deny')}
                </Button>
              </>
            ) : agent.status === 'allowed' ? (
              <ConfirmButton
                tone="danger"
                label={t('agents.actions.deny')}
                question={t('agents.record.denyQuestion', { name: agent.name })}
                confirmLabel={t('agents.actions.deny')}
                disabled={decide.isPending}
                onConfirm={() => act('deny')}
              />
            ) : (
              <ConfirmButton
                label={t('agents.actions.approve')}
                question={t('agents.record.approveQuestion', { name: agent.name })}
                confirmLabel={t('agents.actions.approve')}
                disabled={decide.isPending}
                onConfirm={() => act('approve')}
              />
            )}
          </div>
        )}
        {decide.isError && <Alert>{t(agentErrorKey(decide.error))}</Alert>}
        <p role="status" className="text-sm font-semibold empty:hidden">
          {notice}
        </p>
      </header>

      {!canEdit && <ReadOnlyNote>{t('agents.readOnly')}</ReadOnlyNote>}
      <RecordSheet key={agent.revision} agent={agent} canEdit={canEdit} onReload={onReload} />
      <ApiKeysSheet agentId={agent.id} keys={details.apiKeys} canEdit={canEdit} />
    </>
  )
}

function Fact({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-xs text-ink-muted">{label}</dt>
      <dd className="font-semibold">{children}</dd>
    </div>
  )
}
