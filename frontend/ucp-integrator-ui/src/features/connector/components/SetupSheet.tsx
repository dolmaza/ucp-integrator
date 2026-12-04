import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Stamp } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import { useCreateConnector, useTemplates } from '../api/connectorQueries'
import { actionErrorKey } from '../model/errors'

const blank = ''

/** First run: no connector yet. Name it and pick where its first draft starts from. */
export function SetupSheet({ canEdit }: { canEdit: boolean }) {
  const { t } = useTranslation()
  const templates = useTemplates()
  const create = useCreateConnector()
  const [name, setName] = useState('')
  const [template, setTemplate] = useState<string | null>(null)
  const [nameError, setNameError] = useState<string | undefined>()
  const chosen = template ?? templates.data?.[0]?.key ?? blank

  function submit(event: FormEvent) {
    event.preventDefault()
    const trimmed = name.trim()
    if (!trimmed || trimmed.length > 100) {
      setNameError(t('connector.setup.nameRequired'))
      return
    }
    setNameError(undefined)
    create.mutate({ name: trimmed, templateKey: chosen === blank ? null : chosen })
  }

  return (
    <div className="mx-auto flex w-full max-w-3xl flex-col gap-8">
      <div>
        <h1 className="text-2xl font-extrabold text-balance [font-stretch:85%]">{t('connector.setup.title')}</h1>
        <p className="mt-2 max-w-[70ch] text-base text-pretty text-ink-muted">{t('connector.setup.lede')}</p>
      </div>

      <section aria-labelledby="setup-title" className="border border-rule bg-sheet">
        <div className="flex items-start justify-between gap-4 px-5 py-4 sm:px-6">
          <h2 id="setup-title" className="text-base font-bold">
            {t('connector.setup.sheet')}
          </h2>
          <Stamp tone="void">{t('connector.stamps.none')}</Stamp>
        </div>
        <div aria-hidden className="border-t-2 border-dashed border-rule" />

        {canEdit ? (
          <form onSubmit={submit} noValidate className="flex flex-col gap-5 px-5 py-5 sm:px-6">
            <TextField
              label={t('connector.setup.name')}
              hint={t('connector.setup.nameHint')}
              value={name}
              maxLength={100}
              onChange={(event) => setName(event.target.value)}
              error={nameError}
            />
            <fieldset className="flex flex-col gap-2">
              <legend className="mb-1.5 text-sm font-semibold">{t('connector.setup.startFrom')}</legend>
              {[
                ...(templates.data ?? []),
                { key: blank, name: t('connector.setup.blank'), description: t('connector.setup.blankDetail') },
              ].map((option) => (
                <label
                  key={option.key}
                  className={`grid cursor-pointer grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1 border px-4 py-3.5 transition-colors duration-150 ${
                    chosen === option.key ? 'border-navy-900 bg-paper' : 'border-rule hover:border-navy-700'
                  }`}
                >
                  <input
                    type="radio"
                    name="template"
                    value={option.key}
                    checked={chosen === option.key}
                    onChange={() => setTemplate(option.key)}
                    className="mt-1 size-4 shrink-0"
                  />
                  <span className="text-sm font-semibold">{option.name}</span>
                  <span className="col-start-2 text-sm text-pretty text-ink-muted">{option.description}</span>
                </label>
              ))}
            </fieldset>
            {create.isError && <Alert>{t(actionErrorKey(create.error))}</Alert>}
            <div>
              <Button type="submit" disabled={create.isPending}>
                {create.isPending ? t('connector.setup.creating') : t('connector.setup.create')}
              </Button>
            </div>
          </form>
        ) : (
          <p className="px-5 py-5 text-sm text-ink-muted sm:px-6">{t('connector.setup.readOnly')}</p>
        )}
      </section>
    </div>
  )
}
