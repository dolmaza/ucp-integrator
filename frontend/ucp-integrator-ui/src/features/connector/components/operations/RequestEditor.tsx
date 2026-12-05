import { useTranslation } from 'react-i18next'
import type { OperationDefinition } from '../../api/connectorApi'
import { CodeArea, CodeInput, KeyValueEditor, SelectField } from '@/components/Fields'
import { Sheet } from '@/components/Sheet'
import { sectionId } from './sections'

const methods = ['GET', 'POST', 'PUT', 'PATCH', 'DELETE'] as const

type RequestEditorProps = {
  operation: OperationDefinition
  onChange: (patch: Partial<OperationDefinition>) => void
  readOnly: boolean
}

/** How the canonical call becomes the platform's HTTP request; every text is a Scriban template. */
export function RequestEditor({ operation, onChange, readOnly }: RequestEditorProps) {
  const { t } = useTranslation()
  const method = (operation.method ?? 'GET').toUpperCase()

  return (
    <Sheet
      flush
      id={sectionId('request')}
      level={3}
      title={t('connector.request.title')}
      intro={t('connector.request.intro')}
    >
      <div className="flex flex-col gap-5 px-5 py-5 sm:px-6">
        <div className="grid gap-x-3 gap-y-5 sm:grid-cols-[8rem_minmax(0,1fr)_7rem]">
          <SelectField
            label={t('connector.request.method')}
            value={method}
            disabled={readOnly}
            options={methods.map((m) => ({ value: m, label: m }))}
            onChange={(event) => onChange({ method: event.target.value })}
          />
          <CodeInput
            label={t('connector.request.path')}
            value={operation.path}
            readOnly={readOnly}
            onChange={(event) => onChange({ path: event.target.value })}
          />
          <CodeInput
            label={t('connector.request.timeout')}
            type="number"
            min={1}
            max={120}
            inputMode="numeric"
            value={operation.timeoutSeconds ?? ''}
            placeholder={t('connector.request.timeoutDefault')}
            readOnly={readOnly}
            onChange={(event) =>
              onChange({ timeoutSeconds: event.target.value === '' ? null : Number(event.target.value) })
            }
          />
        </div>
        <KeyValueEditor
          label={t('connector.request.query')}
          keyLabel={t('connector.request.paramName')}
          valueLabel={t('connector.request.paramValue')}
          value={operation.query}
          readOnly={readOnly}
          onChange={(query) => onChange({ query })}
        />
        <KeyValueEditor
          label={t('connector.request.headers')}
          keyLabel={t('connector.request.headerName')}
          valueLabel={t('connector.request.headerValue')}
          value={operation.headers}
          readOnly={readOnly}
          onChange={(headers) => onChange({ headers })}
        />
        {method !== 'GET' && method !== 'DELETE' && (
          <CodeArea
            label={t('connector.request.body')}
            hint={t('connector.request.bodyHint')}
            rows={5}
            value={operation.body ?? ''}
            readOnly={readOnly}
            onChange={(event) => onChange({ body: event.target.value === '' ? null : event.target.value })}
          />
        )}
        <p className="text-xs text-pretty text-ink-muted">{t('connector.request.templateHelp')}</p>
      </div>
    </Sheet>
  )
}
