import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Sheet } from '@/components/Sheet'
import { Stamp } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import type { ApiKey, IssuedApiKey } from '../api/agentsApi'
import { useIssueApiKey, useRevokeApiKey } from '../api/agentsQueries'
import { maxActiveKeys } from '../model/agents'
import { agentErrorKey } from '../model/errors'
import { IssuedKeySlip } from './IssuedKeySlip'

type ApiKeysSheetProps = { agentId: string; keys: readonly ApiKey[]; canEdit: boolean }

/** Keys for platforms that cannot sign requests; each works only alongside this agent's own profile. */
export function ApiKeysSheet({ agentId, keys, canEdit }: ApiKeysSheetProps) {
  const { t, i18n } = useTranslation()
  const issue = useIssueApiKey()
  const revoke = useRevokeApiKey()
  const [label, setLabel] = useState('')
  const [issued, setIssued] = useState<IssuedApiKey | null>(null)
  const [notice, setNotice] = useState('')
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium' })
  const active = keys.filter((key) => key.revokedAt === null).length
  const full = active >= maxActiveKeys
  const error = issue.error ?? revoke.error

  const submit = (event: FormEvent) => {
    event.preventDefault()
    issue.mutate(
      { id: agentId, label: label.trim() || null },
      {
        onSuccess: (key) => {
          setLabel('')
          setNotice('')
          setIssued(key)
        },
      },
    )
  }

  return (
    <Sheet
      title={t('agents.keys.title')}
      intro={t('agents.keys.intro')}
      actions={
        <span className="text-sm text-ink-muted tabular-nums">
          {t('agents.keys.count', { active, max: maxActiveKeys })}
        </span>
      }
    >
      {issued && <IssuedKeySlip issued={issued} onDone={() => setIssued(null)} />}
      <ul className="flex flex-col">
        {keys.length === 0 && <li className="px-5 py-4 text-sm text-ink-muted sm:px-6">{t('agents.keys.empty')}</li>}
        {keys.map((key) => (
          <li
            key={key.id}
            className="flex flex-wrap items-center justify-between gap-3 border-b border-rule-soft px-5 py-3 last:border-b-0 sm:px-6"
          >
            <div className="min-w-0">
              <p className="text-sm font-semibold break-words">{key.label || t('agents.keys.unlabelled')}</p>
              <p className="text-xs text-ink-muted tabular-nums">
                <span className="font-mono">ucpk_{key.prefix}_…</span>
                {' · '}
                {t('agents.keys.issuedOn', { when: dates.format(new Date(key.createdAt)) })}
                {key.revokedAt && ` · ${t('agents.keys.revokedOn', { when: dates.format(new Date(key.revokedAt)) })}`}
              </p>
            </div>
            {key.revokedAt ? (
              <Stamp tone="void">{t('agents.keys.revoked')}</Stamp>
            ) : (
              canEdit && (
                <ConfirmButton
                  tone="danger"
                  label={t('agents.keys.revoke')}
                  question={t('agents.keys.revokeQuestion', { label: key.label || `ucpk_${key.prefix}` })}
                  confirmLabel={t('agents.keys.revoke')}
                  disabled={revoke.isPending}
                  onConfirm={() =>
                    revoke.mutate(
                      { id: agentId, keyId: key.id },
                      {
                        onSuccess: () => setNotice(t('agents.keys.revokedNotice', { label: key.label || key.prefix })),
                      },
                    )
                  }
                />
              )
            )}
          </li>
        ))}
      </ul>
      {canEdit && (
        <>
          <div aria-hidden className="border-t-2 border-dashed border-rule" />
          <form noValidate onSubmit={submit} className="flex flex-col gap-3 px-5 py-5 sm:px-6">
            <div className="flex flex-wrap items-end gap-3">
              <TextField
                label={t('agents.keys.label')}
                hint={t('agents.keys.labelHint')}
                maxLength={100}
                autoComplete="off"
                className="min-w-0 flex-1 basis-64"
                value={label}
                disabled={full}
                onChange={(event) => setLabel(event.target.value)}
              />
              <Button type="submit" disabled={full || issue.isPending} className="mb-[1.375rem]">
                {issue.isPending ? t('agents.keys.issuing') : t('agents.keys.issue')}
              </Button>
            </div>
            {full && (
              <p className="text-sm text-pretty text-ink-muted">{t('agents.keys.full', { max: maxActiveKeys })}</p>
            )}
            {error && <Alert>{t(agentErrorKey(error))}</Alert>}
          </form>
        </>
      )}
      <p role="status" className="px-5 text-sm font-semibold empty:hidden sm:px-6 [&:not(:empty)]:pb-5">
        {notice}
      </p>
    </Sheet>
  )
}
