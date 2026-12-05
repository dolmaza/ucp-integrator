import { Link, useNavigate } from '@tanstack/react-router'
import { Plus } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import { TextField } from '@/components/TextField'
import type { AgentSummary } from '../api/agentsApi'
import { useRegisterAgent } from '../api/agentsQueries'
import { isProfileUrl, profileHost } from '../model/agents'
import { agentErrorKey } from '../model/errors'
import { AgentStamp } from './AgentStamp'

/** The ledger of every agent the gateway knows: met at the gate, or registered here by an admin. */
export function RegistrySheet({ agents: all, canEdit }: { agents: readonly AgentSummary[]; canEdit: boolean }) {
  const { t, i18n } = useTranslation()
  // Waiting agents live in the queue above; the ledger holds those already cleared or turned away.
  const agents = all.filter((agent) => agent.status !== 'pendingApproval')
  const [registering, setRegistering] = useState(false)
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' })
  const numbers = new Intl.NumberFormat(i18n.language)

  return (
    <Sheet
      title={t('agents.registry.title')}
      intro={t('agents.registry.intro')}
      actions={
        canEdit && !registering ? (
          <Button variant="secondary" onClick={() => setRegistering(true)}>
            <Plus aria-hidden className="size-4" strokeWidth={2} />
            {t('agents.register.open')}
          </Button>
        ) : undefined
      }
    >
      {registering && <RegisterForm onClose={() => setRegistering(false)} />}
      {agents.length === 0 ? (
        <p className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">{t('agents.registry.empty')}</p>
      ) : (
        <>
          <div
            aria-hidden
            className="caps hidden grid-cols-[minmax(0,1fr)_9rem_8rem_5rem_8rem] gap-x-4 border-b border-rule px-6 py-2 text-xs font-semibold tracking-[0.06em] text-ink-muted uppercase md:grid"
          >
            <span>{t('agents.registry.columns.agent')}</span>
            <span>{t('agents.registry.columns.status')}</span>
            <span className="text-right">{t('agents.registry.columns.limit')}</span>
            <span className="text-right">{t('agents.registry.columns.keys')}</span>
            <span className="text-right">{t('agents.registry.columns.seen')}</span>
          </div>
          <ul className="flex flex-col">
            {agents.map((agent) => (
              <li
                key={agent.id}
                className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-2 border-b border-rule-soft px-5 py-3.5 last:border-b-0 sm:px-6 md:grid-cols-[minmax(0,1fr)_9rem_8rem_5rem_8rem]"
              >
                <div className="min-w-0">
                  <Link
                    to="/agents/$agentId"
                    params={{ agentId: agent.id }}
                    className="text-sm font-bold underline decoration-rule underline-offset-4 hover:decoration-ink"
                  >
                    {agent.name}
                  </Link>
                  <p className="font-mono text-xs break-all text-ink-muted">{profileHost(agent.profileUrl)}</p>
                </div>
                <div>
                  <AgentStamp status={agent.status} />
                </div>
                <p className="col-span-2 flex flex-wrap gap-x-4 text-xs text-ink-muted tabular-nums md:contents md:text-sm md:text-ink">
                  <span className="md:text-right">
                    <span className="md:sr-only">{t('agents.registry.columns.limit')}: </span>
                    {agent.rateLimitPerMinute === null
                      ? t('agents.registry.policyLimit')
                      : t('agents.registry.limit', { limit: numbers.format(agent.rateLimitPerMinute) })}
                  </span>
                  <span className="md:text-right">
                    <span className="md:sr-only">{t('agents.registry.columns.keys')}: </span>
                    {agent.activeApiKeys}
                  </span>
                  <span className="md:text-right">
                    <span className="md:sr-only">{t('agents.registry.columns.seen')}: </span>
                    {agent.lastSeenAt ? dates.format(new Date(agent.lastSeenAt)) : t('agents.registry.never')}
                  </span>
                </p>
              </li>
            ))}
          </ul>
        </>
      )}
    </Sheet>
  )
}

function RegisterForm({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const register = useRegisterAgent()
  const [profileUrl, setProfileUrl] = useState('')
  const [name, setName] = useState('')
  const [checked, setChecked] = useState(false)
  const urlProblem = checked && !isProfileUrl(profileUrl) ? t('agents.register.urlInvalid') : undefined

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setChecked(true)
    if (!isProfileUrl(profileUrl)) return
    register.mutate(
      { profileUrl: profileUrl.trim(), name: name.trim() || null },
      { onSuccess: (saved) => void navigate({ to: '/agents/$agentId', params: { agentId: saved.agent.id } }) },
    )
  }

  return (
    <form
      noValidate
      onSubmit={submit}
      aria-label={t('agents.register.title')}
      className="grid gap-5 border-b-2 border-dashed border-rule bg-paper px-5 py-5 sm:px-6 md:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]"
    >
      <TextField
        label={t('agents.register.profileUrl')}
        hint={t('agents.register.profileUrlHint')}
        type="url"
        inputMode="url"
        placeholder="https://"
        autoComplete="off"
        spellCheck={false}
        // eslint-disable-next-line jsx-a11y/no-autofocus -- the form opens on request, to be filled in
        autoFocus
        className="[&_input]:font-mono"
        value={profileUrl}
        error={urlProblem}
        onChange={(event) => setProfileUrl(event.target.value)}
      />
      <TextField
        label={t('agents.register.name')}
        hint={t('agents.register.nameHint')}
        maxLength={100}
        autoComplete="off"
        value={name}
        onChange={(event) => setName(event.target.value)}
      />
      <div className="flex flex-col gap-3 md:col-span-2">
        {register.isError && <Alert>{t(agentErrorKey(register.error))}</Alert>}
        <div className="flex flex-wrap gap-2">
          <Button type="submit" disabled={register.isPending}>
            {register.isPending ? t('agents.register.saving') : t('agents.register.save')}
          </Button>
          <Button variant="quiet" onClick={onClose}>
            {t('common.cancel')}
          </Button>
        </div>
      </div>
    </form>
  )
}
