import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { ConfirmButton } from '@/components/ConfirmButton'
import { CodeArea, SelectField } from '@/components/Fields'
import { Sheet } from '@/components/Sheet'
import { Stamp } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import type { ClientCredentials, OAuthClient } from '../api/identityApi'
import {
  useAgentOptions,
  useClients,
  useRegisterClient,
  useRotateClientSecret,
  useUpdateClient,
} from '../api/identityQueries'
import { identityErrorKey, parseRedirectUris } from '../model/identity'
import { Choice, Choices } from './Choice'
import { compact, SecretSlip } from './SecretSlip'

/** The passes issued to agents: one OAuth client per agent, bound to it, with the redirect URIs it may use. */
export function ClientsSheet({ canEdit }: { canEdit: boolean }) {
  const { t } = useTranslation()
  const clients = useClients()
  const rotate = useRotateClientSecret()
  const [registering, setRegistering] = useState(false)
  const [issued, setIssued] = useState<ClientCredentials | null>(null)
  const [editing, setEditing] = useState<string | null>(null)

  return (
    <Sheet
      title={t('identity.clients.title')}
      intro={t('identity.clients.intro')}
      actions={
        canEdit &&
        !registering && (
          <Button variant="secondary" onClick={() => setRegistering(true)}>
            {t('identity.clients.register')}
          </Button>
        )
      }
    >
      {issued && <SecretSlip issued={issued} onDone={() => setIssued(null)} />}
      {registering && (
        <RegisterForm
          onCancel={() => setRegistering(false)}
          onRegistered={(credentials) => {
            setRegistering(false)
            setIssued(credentials)
          }}
        />
      )}
      {rotate.isError && (
        <div className="px-5 pt-4 sm:px-6">
          <Alert>{t(identityErrorKey(rotate.error))}</Alert>
        </div>
      )}
      {clients.isPending ? (
        <p role="status" className="px-5 py-4 text-sm text-ink-muted sm:px-6">
          {t('identity.loading')}
        </p>
      ) : clients.isError ? (
        <div className="px-5 py-4 sm:px-6">
          <Alert>{t('identity.errors.load')}</Alert>
        </div>
      ) : clients.data.length === 0 ? (
        <p className="px-5 py-5 text-sm text-pretty text-ink-muted sm:px-6">{t('identity.clients.none')}</p>
      ) : (
        <ul className="divide-y divide-rule-soft">
          {clients.data.map((client) =>
            editing === client.id ? (
              <li key={client.id}>
                <EditForm client={client} onDone={() => setEditing(null)} />
              </li>
            ) : (
              <li key={client.id} className="flex flex-col gap-3 px-5 py-4 sm:px-6">
                <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-2">
                  <div className="min-w-0 flex-1 basis-64">
                    <p className="text-sm font-bold">{client.name}</p>
                    <p className="mt-0.5 text-sm text-ink-muted">
                      {t('identity.clients.for', { agent: client.agentName })} ·{' '}
                      {t(client.confidential ? 'identity.clients.confidential' : 'identity.clients.public')} ·{' '}
                      <span className="tabular-nums">{t('identity.clients.links', { count: client.activeLinks })}</span>
                    </p>
                  </div>
                  <Stamp tone={client.disabledAt ? 'void' : 'cleared'}>
                    {t(client.disabledAt ? 'identity.clients.disabled' : 'identity.clients.active')}
                  </Stamp>
                </div>
                <dl className="grid gap-x-4 gap-y-1 text-sm sm:grid-cols-[8rem_minmax(0,1fr)]">
                  <dt className="text-ink-muted">{t('identity.clients.clientId')}</dt>
                  <dd className="font-mono text-xs leading-5 break-all">{compact(client.id)}</dd>
                  <dt className="text-ink-muted">{t('identity.clients.redirects')}</dt>
                  <dd className="flex flex-col font-mono text-xs leading-5 break-all">
                    {client.redirectUris.map((uri) => (
                      <span key={uri}>{uri}</span>
                    ))}
                  </dd>
                </dl>
                {canEdit && (
                  <div className="flex flex-wrap items-center gap-2">
                    <Button variant="secondary" onClick={() => setEditing(client.id)}>
                      {t('identity.clients.edit')}
                    </Button>
                    {client.confidential && (
                      <ConfirmButton
                        label={t('identity.clients.rotate')}
                        question={t('identity.clients.rotateQuestion', { name: client.name })}
                        confirmLabel={t('identity.clients.rotateConfirm')}
                        disabled={rotate.isPending}
                        onConfirm={() => rotate.mutate(client.id, { onSuccess: setIssued })}
                      />
                    )}
                  </div>
                )}
              </li>
            ),
          )}
        </ul>
      )}
    </Sheet>
  )
}

function RegisterForm({
  onCancel,
  onRegistered,
}: {
  onCancel: () => void
  onRegistered: (credentials: ClientCredentials) => void
}) {
  const { t } = useTranslation()
  const agents = useAgentOptions(true)
  const register = useRegisterClient()
  const [agentId, setAgentId] = useState('')
  const [name, setName] = useState('')
  const [uris, setUris] = useState('')
  const [confidential, setConfidential] = useState(true)
  const allowed = (agents.data ?? []).filter((agent) => agent.status === 'allowed')

  const submit = (event: FormEvent) => {
    event.preventDefault()
    register.mutate(
      { agentId, name: name.trim(), redirectUris: parseRedirectUris(uris), confidential },
      { onSuccess: onRegistered },
    )
  }

  return (
    <form noValidate onSubmit={submit} className="flex flex-col gap-5 border-b border-rule bg-paper px-5 py-5 sm:px-6">
      <h3 className="text-base font-bold">{t('identity.clients.registerTitle')}</h3>
      <div className="grid gap-5 sm:grid-cols-2">
        <SelectField
          label={t('identity.clients.agent')}
          hint={t('identity.clients.agentHint')}
          value={agentId}
          onChange={(event) => setAgentId(event.target.value)}
          options={[
            { value: '', label: t(agents.isPending ? 'identity.loading' : 'identity.clients.pickAgent') },
            ...allowed.map((agent) => ({ value: agent.id, label: agent.name })),
          ]}
        />
        <TextField
          label={t('identity.clients.name')}
          hint={t('identity.clients.nameHint')}
          autoComplete="off"
          maxLength={100}
          value={name}
          onChange={(event) => setName(event.target.value)}
        />
      </div>
      <CodeArea
        label={t('identity.clients.redirects')}
        hint={t('identity.clients.redirectsHint')}
        rows={3}
        value={uris}
        onChange={(event) => setUris(event.target.value)}
      />
      <Choices legend={t('identity.clients.type')} disabled={false}>
        {([true, false] as const).map((value) => (
          <Choice
            key={String(value)}
            name="confidential"
            checked={confidential === value}
            onSelect={() => setConfidential(value)}
            title={t(value ? 'identity.clients.confidential' : 'identity.clients.public')}
            detail={t(value ? 'identity.clients.confidentialDetail' : 'identity.clients.publicDetail')}
          />
        ))}
      </Choices>
      {register.isError && <Alert>{t(identityErrorKey(register.error))}</Alert>}
      <div className="flex flex-wrap items-center gap-2">
        <Button type="submit" disabled={!agentId || !name.trim() || !uris.trim() || register.isPending}>
          {register.isPending ? t('identity.clients.registering') : t('identity.clients.registerSubmit')}
        </Button>
        <Button variant="quiet" onClick={onCancel}>
          {t('common.cancel')}
        </Button>
      </div>
    </form>
  )
}

function EditForm({ client, onDone }: { client: OAuthClient; onDone: () => void }) {
  const { t } = useTranslation()
  const update = useUpdateClient()
  const [name, setName] = useState(client.name)
  const [uris, setUris] = useState(client.redirectUris.join('\n'))

  const submit = (disabled: boolean) =>
    update.mutate(
      { id: client.id, revision: client.revision, name: name.trim(), redirectUris: parseRedirectUris(uris), disabled },
      { onSuccess: onDone },
    )

  return (
    <form
      noValidate
      onSubmit={(event) => {
        event.preventDefault()
        submit(client.disabledAt !== null)
      }}
      className="flex flex-col gap-5 bg-paper px-5 py-5 sm:px-6"
    >
      <h3 className="text-base font-bold">{t('identity.clients.editTitle', { name: client.name })}</h3>
      <TextField
        label={t('identity.clients.name')}
        autoComplete="off"
        maxLength={100}
        className="sm:max-w-md"
        value={name}
        onChange={(event) => setName(event.target.value)}
      />
      <CodeArea
        label={t('identity.clients.redirects')}
        hint={t('identity.clients.redirectsHint')}
        rows={3}
        value={uris}
        onChange={(event) => setUris(event.target.value)}
      />
      {update.isError && <Alert>{t(identityErrorKey(update.error))}</Alert>}
      <div className="flex flex-wrap items-center gap-2">
        <Button type="submit" disabled={!name.trim() || !uris.trim() || update.isPending}>
          {t('identity.clients.saveClient')}
        </Button>
        {client.disabledAt ? (
          <Button variant="secondary" disabled={update.isPending} onClick={() => submit(false)}>
            {t('identity.clients.enable')}
          </Button>
        ) : (
          <ConfirmButton
            label={t('identity.clients.disable')}
            question={t('identity.clients.disableQuestion', { name: client.name })}
            confirmLabel={t('identity.clients.disableConfirm')}
            tone="danger"
            disabled={update.isPending}
            onConfirm={() => submit(true)}
          />
        )}
        <Button variant="quiet" onClick={onDone}>
          {t('common.cancel')}
        </Button>
      </div>
    </form>
  )
}
