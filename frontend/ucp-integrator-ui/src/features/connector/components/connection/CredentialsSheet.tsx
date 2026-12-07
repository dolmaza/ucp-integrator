import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { useCurrentAdmin } from '@/features/auth'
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
/** A host, or a host and port: no scheme, path or wildcard (the API checks the same). */
const secretHost = /^(?:[\p{L}\p{N}.-]+|\[[0-9a-f:.]+\])(?::\d{1,5})?$/iu

const parseHosts = (text: string) => text.split(/[\s,]+/).filter(Boolean)

/**
 * The key vault. Values go in and never come back out: the list shows names, when each was last set and the
 * hosts it may be sent to, and the definition refers to them by name. Only an admin says where a secret may
 * go: whoever edits the connector picks its base URL, so that choice is what keeps a secret from being sent
 * to another server.
 */
export function CredentialsSheet() {
  const { t, i18n } = useTranslation()
  const { canEdit, version } = useWorkspace()
  const canBind = (useCurrentAdmin().data?.roles ?? []).includes('Admin')
  const secrets = useSecrets()
  const store = useSetSecret()
  const remove = useDeleteSecret()
  const [name, setName] = useState(version.missingSecrets[0] ?? '')
  const [value, setValue] = useState('')
  const [hosts, setHosts] = useState('')
  const [errors, setErrors] = useState<{ name?: string; value?: string; hosts?: string }>({})
  const [notice, setNotice] = useState('')
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })

  const stored = secrets.data ?? []
  const referenced = new Set([...version.missingSecrets])

  function submit(event: FormEvent) {
    event.preventDefault()
    const allowedHosts = canBind ? parseHosts(hosts) : []
    // An admin may change only where a stored secret goes, without typing its value again.
    const bindingOnly = !value && allowedHosts.length > 0 && stored.some((secret) => secret.name === name)
    const next = {
      name: secretName.test(name) ? undefined : t('connector.credentials.nameInvalid'),
      value: value || bindingOnly ? undefined : t('connector.credentials.valueRequired'),
      hosts: allowedHosts.every((host) => secretHost.test(host)) ? undefined : t('connector.credentials.hostsInvalid'),
    }
    setErrors(next)
    if (next.name || next.value || next.hosts) return
    store.mutate(
      { name, ...(value ? { value } : {}), ...(allowedHosts.length > 0 ? { allowedHosts } : {}) },
      {
        onSuccess: () => {
          setValue('')
          setHosts('')
          setNotice(t(bindingOnly ? 'connector.credentials.bound' : 'connector.credentials.stored', { name }))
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
              {secret.allowedHosts.length > 0 ? (
                <p className="text-xs text-ink-muted">
                  {t('connector.credentials.sentTo')}{' '}
                  <span className="font-mono break-all">{secret.allowedHosts.join(', ')}</span>
                </p>
              ) : (
                <p className="text-xs text-pending">{t('connector.credentials.unbound')}</p>
              )}
            </div>
            {canBind && secret.allowedHosts.length > 0 && (
              <ConfirmButton
                label={t('connector.credentials.unbind')}
                question={t('connector.credentials.unbindQuestion', { name: secret.name })}
                confirmLabel={t('connector.credentials.unbindConfirm')}
                onConfirm={() =>
                  // An empty list is the instruction to bind the secret to no host; leaving the list out keeps it.
                  store.mutate(
                    { name: secret.name, allowedHosts: [] },
                    { onSuccess: () => setNotice(t('connector.credentials.unbindDone', { name: secret.name })) },
                  )
                }
              />
            )}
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
            {canBind && (
              <TextField
                label={t('connector.credentials.hosts')}
                hint={t('connector.credentials.hostsHint')}
                value={hosts}
                autoComplete="off"
                spellCheck={false}
                className="md:col-span-2 [&_input]:font-mono"
                onChange={(event) => setHosts(event.target.value)}
                error={errors.hosts}
              />
            )}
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
