import { useTranslation } from 'react-i18next'
import type { Definition, PaymentPath } from '../../api/connectorApi'
import { paymentPaths } from '../../model/operations'
import { CodeArea, CodeInput, KeyValueEditor, SelectField } from '@/components/Fields'
import { Sheet } from '@/components/Sheet'
import { useWorkspace } from '../workspace'
import { CredentialsSheet } from './CredentialsSheet'

type Auth = NonNullable<Definition['auth']>
type Scheme = NonNullable<Auth['scheme']>

const schemes: readonly Scheme[] = ['none', 'apiKey', 'basic', 'oAuth2ClientCredentials', 'hmac']

/** The fields each auth scheme reads; everything else in `auth` is ignored by that scheme. */
const schemeFields: Record<Scheme, readonly (keyof Auth)[]> = {
  none: [],
  apiKey: ['secretRef', 'headerName', 'queryParameter'],
  basic: ['username', 'secretRef'],
  oAuth2ClientCredentials: ['clientId', 'secretRef', 'tokenUrl', 'scope'],
  hmac: ['secretRef', 'headerName', 'timestampHeader', 'payloadTemplate', 'encoding'],
}

export function ConnectionTab() {
  const { t } = useTranslation()
  const { definition, setDefinition, editable } = useWorkspace()
  const readOnly = !editable
  const auth = definition.auth ?? {}
  const scheme = auth.scheme ?? 'none'
  const set = (change: Partial<Definition>) => setDefinition((current) => ({ ...current, ...change }))
  const setAuth = (change: Partial<Auth>) => set({ auth: { ...auth, ...change } })

  return (
    <div className="flex flex-col gap-8">
      <Sheet title={t('connector.connection.title')} intro={t('connector.connection.intro')}>
        <div className="flex flex-col gap-5 px-5 py-5 sm:px-6">
          <div className="grid gap-5 md:grid-cols-[minmax(0,1fr)_9rem]">
            <CodeInput
              label={t('connector.connection.baseUrl')}
              hint={t('connector.connection.baseUrlHint')}
              value={definition.baseUrl}
              readOnly={readOnly}
              onChange={(event) => set({ baseUrl: event.target.value })}
            />
            <CodeInput
              label={t('connector.connection.timeout')}
              type="number"
              min={1}
              max={120}
              inputMode="numeric"
              value={definition.timeoutSeconds ?? ''}
              readOnly={readOnly}
              onChange={(event) =>
                set({ timeoutSeconds: event.target.value === '' ? undefined : Number(event.target.value) })
              }
            />
          </div>
          <CodeArea
            label={t('connector.connection.allowedUrls')}
            hint={t('connector.connection.allowedUrlsHint')}
            rows={2}
            value={(definition.allowedUrls ?? []).join('\n')}
            readOnly={readOnly}
            onChange={(event) =>
              set({
                allowedUrls: event.target.value
                  .split('\n')
                  .map((line) => line.trim())
                  .filter(Boolean),
              })
            }
          />
          <KeyValueEditor
            label={t('connector.connection.headers')}
            hint={t('connector.connection.headersHint')}
            keyLabel={t('connector.request.headerName')}
            valueLabel={t('connector.request.headerValue')}
            value={definition.headers}
            readOnly={readOnly}
            onChange={(headers) => set({ headers })}
          />
          <KeyValueEditor
            label={t('connector.connection.variables')}
            hint={t('connector.connection.variablesHint')}
            keyLabel={t('connector.connection.variableName')}
            valueLabel={t('connector.connection.variableValue')}
            value={definition.variables}
            readOnly={readOnly}
            onChange={(variables) => set({ variables })}
          />
        </div>
      </Sheet>

      <Sheet title={t('connector.auth.title')} intro={t('connector.auth.intro')}>
        <div className="grid gap-5 px-5 py-5 sm:px-6 md:grid-cols-2">
          <SelectField
            label={t('connector.auth.scheme')}
            value={scheme}
            disabled={readOnly}
            options={schemes.map((s) => ({ value: s, label: t(`connector.auth.schemes.${s}`) }))}
            onChange={(event) => setAuth({ scheme: event.target.value as Scheme })}
          />
          {schemeFields[scheme].map((field) =>
            field === 'encoding' ? (
              <SelectField
                key={field}
                label={t('connector.auth.fields.encoding')}
                value={auth.encoding ?? 'hex'}
                disabled={readOnly}
                options={[
                  { value: 'hex', label: 'hex' },
                  { value: 'base64', label: 'base64' },
                ]}
                onChange={(event) => setAuth({ encoding: event.target.value as 'hex' | 'base64' })}
              />
            ) : (
              <CodeInput
                key={field}
                label={t(`connector.auth.fields.${field}`)}
                hint={field === 'secretRef' ? t('connector.auth.secretRefHint') : undefined}
                value={(auth[field] as string | null | undefined) ?? ''}
                readOnly={readOnly}
                onChange={(event) => setAuth({ [field]: event.target.value || null })}
              />
            ),
          )}
        </div>
      </Sheet>

      <Sheet title={t('connector.connection.paymentPaths')} intro={t('connector.connection.paymentPathsIntro')}>
        <fieldset className="grid gap-2 px-5 py-5 sm:grid-cols-2 sm:px-6">
          <legend className="sr-only">{t('connector.connection.paymentPaths')}</legend>
          {paymentPaths.map((path) => {
            const on = definition.paymentPaths?.includes(path) ?? false
            return (
              <label
                key={path}
                className={`grid grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1 border px-4 py-3 ${on ? 'border-navy-900' : 'border-rule'} ${readOnly ? '' : 'cursor-pointer hover:border-navy-700'}`}
              >
                <input
                  type="checkbox"
                  checked={on}
                  disabled={readOnly}
                  onChange={() => {
                    const current = definition.paymentPaths ?? []
                    set({
                      paymentPaths: on
                        ? current.filter((p) => p !== path)
                        : paymentPaths.filter((p): p is PaymentPath => p === path || current.includes(p)),
                    })
                  }}
                  className="mt-1 size-4 shrink-0"
                />
                <span className="text-sm font-semibold">{t(`connector.payments.${path}`)}</span>
                <span className="col-start-2 text-xs text-pretty text-ink-muted">
                  {t(`connector.payments.${path}Detail`)}
                </span>
              </label>
            )
          })}
        </fieldset>
      </Sheet>

      <CredentialsSheet />
    </div>
  )
}
