import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import { TextField } from '@/components/TextField'
import { isApiError } from '@/shared/api/httpClient'
import type { AgentSummary } from '../api/agentsApi'
import { useUpdateAgent } from '../api/agentsQueries'
import { maxRateLimit, parseRateLimit } from '../model/agents'
import { agentErrorKey } from '../model/errors'

type RecordSheetProps = { agent: AgentSummary; canEdit: boolean; onReload: () => void }

/** What the console calls the agent, and how many requests a minute it may send. */
export function RecordSheet({ agent, canEdit, onReload }: RecordSheetProps) {
  const { t } = useTranslation()
  const update = useUpdateAgent()
  const [name, setName] = useState(agent.name)
  const [limit, setLimit] = useState(agent.rateLimitPerMinute?.toString() ?? '')
  const [checked, setChecked] = useState(false)
  const parsed = parseRateLimit(limit)
  const dirty = name.trim() !== agent.name || !parsed.ok || parsed.value !== agent.rateLimitPerMinute
  const stale = isApiError(update.error, 409)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setChecked(true)
    if (!parsed.ok || name.trim() === '') return
    update.mutate({ id: agent.id, revision: agent.revision, name: name.trim(), rateLimitPerMinute: parsed.value })
  }

  return (
    <Sheet title={t('agents.record.title')} intro={t('agents.record.intro')}>
      <form noValidate onSubmit={submit} className="grid gap-5 px-5 py-5 sm:px-6 md:grid-cols-[minmax(0,1fr)_14rem]">
        <TextField
          label={t('agents.record.name')}
          maxLength={100}
          autoComplete="off"
          readOnly={!canEdit}
          value={name}
          error={checked && name.trim() === '' ? t('agents.record.nameRequired') : undefined}
          onChange={(event) => setName(event.target.value)}
        />
        <TextField
          label={t('agents.record.rateLimit')}
          hint={t('agents.record.rateLimitHint')}
          inputMode="numeric"
          autoComplete="off"
          placeholder={t('agents.record.rateLimitPlaceholder')}
          readOnly={!canEdit}
          className="[&_input]:text-right [&_input]:tabular-nums"
          value={limit}
          error={checked && !parsed.ok ? t('agents.record.rateLimitInvalid', { max: maxRateLimit }) : undefined}
          onChange={(event) => setLimit(event.target.value)}
          trailing={
            <span className="flex items-center pr-3 text-sm text-ink-muted">{t('agents.record.perMinute')}</span>
          }
        />
        {canEdit && (
          <div className="flex flex-col gap-3 md:col-span-2">
            {update.isError && <Alert>{t(stale ? 'agents.errors.stale' : agentErrorKey(update.error))}</Alert>}
            <div className="flex flex-wrap gap-2">
              {stale ? (
                <Button onClick={onReload}>{t('agents.record.reload')}</Button>
              ) : (
                <Button type="submit" disabled={!dirty || update.isPending}>
                  {update.isPending ? t('agents.record.saving') : t('agents.record.save')}
                </Button>
              )}
            </div>
          </div>
        )}
      </form>
    </Sheet>
  )
}
