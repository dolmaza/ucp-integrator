import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import type { AgentSummary } from '../api/agentsApi'
import { useDecideAgent } from '../api/agentsQueries'
import { profileHost } from '../model/agents'
import { agentErrorKey } from '../model/errors'

type WaitingSheetProps = {
  agents: readonly AgentSummary[]
  canEdit: boolean
  /** Announces each decision, since the line it was made on leaves the queue. */
  onDecided: (message: string) => void
}

/** Agents the policy held for approval, oldest first, each decided on its own line. */
export function WaitingSheet({ agents, canEdit, onDecided }: WaitingSheetProps) {
  const { t, i18n } = useTranslation()
  const decide = useDecideAgent()
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })
  const deciding = decide.isPending ? decide.variables.id : null

  const act = (agent: AgentSummary, decision: 'approve' | 'deny') =>
    decide.mutate(
      { id: agent.id, decision },
      { onSuccess: () => onDecided(t(`agents.waiting.${decision}d`, { name: agent.name })) },
    )

  return (
    <Sheet
      title={t('agents.waiting.title')}
      intro={agents.length === 0 ? t('agents.waiting.introEmpty') : t('agents.waiting.intro', { count: agents.length })}
      actions={
        agents.length > 0 ? (
          <span className="hidden text-2xl font-extrabold tabular-nums [font-stretch:85%] sm:inline" aria-hidden>
            {agents.length}
          </span>
        ) : undefined
      }
    >
      {decide.isError && (
        <div className="px-5 pt-4 sm:px-6">
          <Alert>{t(agentErrorKey(decide.error))}</Alert>
        </div>
      )}
      {agents.length === 0 ? (
        <p className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">{t('agents.waiting.empty')}</p>
      ) : (
        <ul className="flex flex-col">
          {agents.map((agent) => (
            <li
              key={agent.id}
              className="grid gap-x-6 gap-y-3 border-b border-rule-soft px-5 py-4 last:border-b-0 sm:px-6 md:grid-cols-[minmax(0,1fr)_auto] md:items-center"
            >
              <div className="min-w-0">
                <Link
                  to="/agents/$agentId"
                  params={{ agentId: agent.id }}
                  className="text-base font-bold underline decoration-rule underline-offset-4 hover:decoration-ink"
                >
                  {agent.name}
                </Link>
                <p className="mt-0.5 font-mono text-sm break-all text-ink-muted">{profileHost(agent.profileUrl)}</p>
                <p className="mt-1 text-xs text-ink-muted tabular-nums">
                  {t('agents.waiting.arrived', { when: dates.format(new Date(agent.createdAt)) })}
                  {' · '}
                  {t(`agents.auth.${agent.lastAuthMethod ?? 'unknown'}`)}
                </p>
              </div>
              {canEdit && (
                <div className="flex flex-wrap gap-2">
                  <Button
                    aria-label={t('agents.actions.approveNamed', { name: agent.name })}
                    disabled={deciding !== null}
                    onClick={() => act(agent, 'approve')}
                  >
                    {deciding === agent.id && decide.variables?.decision === 'approve'
                      ? t('agents.actions.approving')
                      : t('agents.actions.approve')}
                  </Button>
                  <Button
                    variant="secondary"
                    aria-label={t('agents.actions.denyNamed', { name: agent.name })}
                    disabled={deciding !== null}
                    onClick={() => act(agent, 'deny')}
                  >
                    {t('agents.actions.deny')}
                  </Button>
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
    </Sheet>
  )
}
