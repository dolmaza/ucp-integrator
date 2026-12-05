import { useState, type FormEvent, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import { Stamp } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import type { SecurityPolicy } from '../api/securityApi'
import { useSaveSecurityPolicy } from '../api/securityQueries'
import {
  checkDraft,
  draftChanged,
  isStale,
  limits,
  newAgentStatuses,
  securityErrorKey,
  toDraft,
  toInput,
  type PolicyDraft,
} from '../model/policy'

type PolicySheetProps = { saved: SecurityPolicy; canEdit: boolean; onReload: () => void }

/** The standing orders at the gate: each choice states what it does to an agent's next request. */
export function PolicySheet({ saved, canEdit, onReload }: PolicySheetProps) {
  const { t, i18n } = useTranslation()
  const save = useSaveSecurityPolicy()
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })
  const [draft, setDraft] = useState<PolicyDraft>(() => toDraft(saved))
  const [checked, setChecked] = useState(false)
  const problems = checked ? checkDraft(draft) : {}
  const dirty = draftChanged(draft, saved)
  const stale = isStale(save.error)

  const edit = (change: Partial<PolicyDraft>) => {
    save.reset()
    setDraft({ ...draft, ...change })
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setChecked(true)
    if (Object.keys(checkDraft(draft)).length > 0) {
      requestAnimationFrame(() => document.querySelector<HTMLInputElement>('[aria-invalid="true"]')?.focus())
      return
    }
    save.mutate(toInput(draft, saved.revision))
  }

  return (
    <Sheet
      title={t('security.policy.title')}
      intro={t('security.policy.intro')}
      actions={
        saved.revision === 0 || !saved.updatedAt ? (
          <Stamp tone="void">{t('security.policy.defaults')}</Stamp>
        ) : (
          <span className="text-sm text-ink-muted tabular-nums">
            {t('security.policy.savedAt', { when: dates.format(new Date(saved.updatedAt)) })}
          </span>
        )
      }
    >
      <form noValidate onSubmit={submit} className="flex flex-col gap-6 px-5 py-5 sm:px-6">
        <Choices legend={t('security.policy.signed.legend')} disabled={!canEdit}>
          {([true, false] as const).map((value) => (
            <Choice
              key={String(value)}
              name="requireSignedRequests"
              checked={draft.requireSignedRequests === value}
              onSelect={() => edit({ requireSignedRequests: value })}
              title={t(`security.policy.signed.${value ? 'required' : 'optional'}`)}
              detail={t(`security.policy.signed.${value ? 'requiredDetail' : 'optionalDetail'}`)}
            />
          ))}
        </Choices>

        <Choices legend={t('security.policy.newAgents.legend')} disabled={!canEdit} columns={3}>
          {newAgentStatuses.map((status) => (
            <Choice
              key={status}
              name="newAgentStatus"
              checked={draft.newAgentStatus === status}
              onSelect={() => edit({ newAgentStatus: status })}
              title={t(`security.policy.newAgents.${status}`)}
              detail={t(`security.policy.newAgents.${status}Detail`)}
            />
          ))}
        </Choices>

        <div className="grid gap-5 sm:grid-cols-2">
          <TextField
            label={t('security.policy.rateLimit')}
            hint={t('security.policy.rateLimitHint')}
            inputMode="numeric"
            autoComplete="off"
            readOnly={!canEdit}
            className="[&_input]:text-right [&_input]:tabular-nums"
            value={draft.defaultRateLimitPerMinute}
            error={problems.rateLimit && t('security.policy.rateLimitInvalid', limits.rateLimit)}
            onChange={(event) => edit({ defaultRateLimitPerMinute: event.target.value })}
            trailing={<Unit>{t('security.policy.perMinute')}</Unit>}
          />
          <TextField
            label={t('security.policy.retention')}
            hint={t('security.policy.retentionHint')}
            inputMode="numeric"
            autoComplete="off"
            readOnly={!canEdit}
            className="[&_input]:text-right [&_input]:tabular-nums"
            value={draft.dataRetentionDays}
            error={problems.retentionDays && t('security.policy.retentionInvalid', limits.retentionDays)}
            onChange={(event) => edit({ dataRetentionDays: event.target.value })}
            trailing={<Unit>{t('security.policy.days')}</Unit>}
          />
        </div>

        {canEdit && (
          <div className="flex flex-col gap-3 border-t border-rule-soft pt-5">
            {save.isError && <Alert>{t(stale ? 'security.errors.stale' : securityErrorKey(save.error))}</Alert>}
            <div className="flex flex-wrap items-center gap-2">
              {stale ? (
                <Button onClick={onReload}>{t('security.policy.reload')}</Button>
              ) : (
                <Button type="submit" disabled={!dirty || save.isPending}>
                  {save.isPending ? t('security.policy.saving') : t('security.policy.save')}
                </Button>
              )}
              {dirty && !save.isPending && (
                <Button variant="quiet" onClick={() => setDraft(toDraft(saved))}>
                  {t('security.policy.revert')}
                </Button>
              )}
            </div>
          </div>
        )}
      </form>
    </Sheet>
  )
}

function Choices({
  legend,
  disabled,
  columns = 2,
  children,
}: {
  legend: string
  disabled: boolean
  columns?: 2 | 3
  children: ReactNode
}) {
  return (
    <fieldset className="flex flex-col gap-2" disabled={disabled}>
      <legend className="mb-1.5 text-sm font-semibold">{legend}</legend>
      <div className={`grid gap-2 ${columns === 3 ? 'md:grid-cols-3' : 'md:grid-cols-2'}`}>{children}</div>
    </fieldset>
  )
}

type ChoiceProps = { name: string; checked: boolean; onSelect: () => void; title: string; detail: string }

function Choice({ name, checked, onSelect, title, detail }: ChoiceProps) {
  return (
    <label
      className={`grid grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1 border px-4 py-3.5 transition-colors duration-150 ${
        checked ? 'border-navy-900 bg-paper' : 'border-rule'
      } has-enabled:cursor-pointer has-enabled:hover:border-navy-700`}
    >
      <input type="radio" name={name} checked={checked} onChange={onSelect} className="mt-1 size-4 shrink-0" />
      <span className="text-sm font-semibold">{title}</span>
      <span className="col-start-2 text-sm text-pretty text-ink-muted">{detail}</span>
    </label>
  )
}

function Unit({ children }: { children: string }) {
  return <span className="flex items-center pr-3 text-sm whitespace-nowrap text-ink-muted">{children}</span>
}
