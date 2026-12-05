import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { PasswordField } from '@/components/PasswordField'
import { TextField } from '@/components/TextField'
import { useDeleteSecret, useSecrets, useSetSecret } from '../../api/connectorQueries'
import { actionErrorKey } from '../../model/errors'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Sheet } from '@/components/Sheet'
import { useWorkspace } from '../workspace'

const secretName = /^[a-z0-9][a-z0-9._-]{0,63}$/

/**
 * The key vault. Values go in and never come back out: the list shows names and when each was last
 * set, and the definition refers to them by name.
 */
export function CredentialsSheet() {
  const { t, i18n } = useTranslation()
  const { canEdit, version } = useWorkspace()
  const secrets = useSecrets()
  const store = useSetSecret()
  const remove = useDeleteSecret()
  const [name, setName] = useState(version.missingSecrets[0] ?? '')
  const [value, setValue] = useState('')
  const [errors, setErrors] = useState<{ name?: string; value?: string }>({})
  const [notice, setNotice] = useState('')
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })

  const stored = secrets.data ?? []
  const referenced = new Set([...version.missingSecrets])

  function submit(event: FormEvent) {
    event.preventDefault()
    const next = {
      name: secretName.test(name) ? undefined : t('connector.credentials.nameInvalid'),
      value: value ? undefined : t('connector.credentials.valueRequired'),
    }
    setErrors(next)
    if (next.name || next.value) return
    store.mutate(
      { name, value },
      {
        onSuccess: () => {
          setValue('')
          setNotice(t('connector.credentials.stored', { name }))
        },
      },
    )
  }

  return (
    <Sheet title={t('connector.credentials.title')} intro={t('connector.credentials.intro')}>
      {secrets.isError && (
        <div className="px-5 pt-4 sm:px-6">
          <Alert>{t('connector.errors.load')}</Alert>
        </div>
      )}
      <ul className="flex flex-col">
        {stored.length === 0 && !secrets.isPending && (
          <li className="px-5 py-4 text-sm text-ink-muted sm:px-6">{t('connector.credentials.empty')}</li>
        )}
        {stored.map((secret) => (
          <li
            key={secret.name}
            className="flex flex-wrap items-center justify-between gap-3 border-b border-rule-soft px-5 py-3 last:border-b-0 sm:px-6"
          >
            <div className="min-w-0">
              <p className="font-mono text-sm font-semibold break-all">{secret.name}</p>
              <p className="text-xs text-ink-muted tabular-nums">
                {t('connector.credentials.updated', { when: dates.format(new Date(secret.updatedAt)) })}
              </p>
            </div>
            {canEdit && (
              <ConfirmButton
                tone="danger"
                label={t('connector.credentials.delete')}
                question={t('connector.credentials.deleteQuestion', { name: secret.name })}
                confirmLabel={t('connector.credentials.deleteConfirm')}
                onConfirm={() =>
                  remove.mutate(secret.name, {
                    onSuccess: () => setNotice(t('connector.credentials.deleted', { name: secret.name })),
                  })
                }
              />
            )}
          </li>
        ))}
        {[...referenced].map((missing) => (
          <li
            key={missing}
            className="flex flex-wrap items-center justify-between gap-3 border-b border-dashed border-pending px-5 py-3 last:border-b-0 sm:px-6"
          >
            <p className="font-mono text-sm font-semibold break-all">{missing}</p>
            <span className="text-sm text-pending">{t('connector.credentials.missing')}</span>
          </li>
        ))}
      </ul>

      {canEdit && (
        <>
          <div aria-hidden className="border-t-2 border-dashed border-rule" />
          <form onSubmit={submit} noValidate className="grid gap-5 px-5 py-5 sm:px-6 md:grid-cols-2">
            <TextField
              label={t('connector.credentials.name')}
              hint={t('connector.credentials.nameHint')}
              value={name}
              autoComplete="off"
              spellCheck={false}
              className="[&_input]:font-mono"
              onChange={(event) => setName(event.target.value)}
              error={errors.name}
            />
            <PasswordField
              label={t('connector.credentials.value')}
              hint={t('connector.credentials.valueHint')}
              value={value}
              autoComplete="new-password"
              onChange={(event) => setValue(event.target.value)}
              error={errors.value}
            />
            <div className="flex flex-col gap-3 md:col-span-2">
              {(store.isError || remove.isError) && <Alert>{t(actionErrorKey(store.error ?? remove.error))}</Alert>}
              <div>
                <Button type="submit" disabled={store.isPending}>
                  {store.isPending ? t('connector.credentials.storing') : t('connector.credentials.store')}
                </Button>
              </div>
            </div>
          </form>
        </>
      )}
      <p role="status" className="px-5 text-sm font-semibold empty:hidden sm:px-6 [&:not(:empty)]:pb-5">
        {notice}
      </p>
    </Sheet>
  )
}
