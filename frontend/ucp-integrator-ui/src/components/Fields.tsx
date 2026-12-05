import { Plus, X } from 'lucide-react'
import {
  useId,
  type InputHTMLAttributes,
  type ReactNode,
  type SelectHTMLAttributes,
  type TextareaHTMLAttributes,
} from 'react'
import { useTranslation } from 'react-i18next'

const frame =
  'border border-rule bg-sheet text-ink transition-colors duration-150 hover:border-navy-700 focus:border-navy-900 disabled:bg-paper disabled:text-ink-muted disabled:hover:border-rule'
/** Text fields go paper when read-only. Not selects: Chromium matches every <select> as :read-only. */
const box = `${frame} read-only:bg-paper read-only:hover:border-rule`

type LabelledProps = {
  label: string
  hint?: ReactNode
  children: (id: string, hintId?: string) => ReactNode
  className?: string
}

function Labelled({ label, hint, children, className = '' }: LabelledProps) {
  const id = useId()
  const hintId = hint ? `${id}-hint` : undefined
  return (
    <div className={`flex min-w-0 flex-col gap-1.5 ${className}`}>
      <label htmlFor={id} className="text-sm font-semibold">
        {label}
      </label>
      {children(id, hintId)}
      {hint && (
        <p id={hintId} className="text-xs text-pretty text-ink-muted">
          {hint}
        </p>
      )}
    </div>
  )
}

type CodeInputProps = InputHTMLAttributes<HTMLInputElement> & { label: string; hint?: ReactNode; mono?: boolean }

/** A one-line field; paths, templates and identifiers are typed in the mono face. */
export function CodeInput({ label, hint, mono = true, className = '', ...input }: CodeInputProps) {
  return (
    <Labelled label={label} hint={hint} className={className}>
      {(id, hintId) => (
        <input
          id={id}
          aria-describedby={hintId}
          spellCheck={false}
          autoComplete="off"
          className={`min-h-11 w-full min-w-0 px-3 text-sm outline-none ${mono ? 'font-mono' : ''} ${box}`}
          {...input}
        />
      )}
    </Labelled>
  )
}

type CodeAreaProps = TextareaHTMLAttributes<HTMLTextAreaElement> & { label: string; hint?: ReactNode }

export function CodeArea({ label, hint, className = '', rows = 4, ...area }: CodeAreaProps) {
  return (
    <Labelled label={label} hint={hint} className={className}>
      {(id, hintId) => (
        <textarea
          id={id}
          aria-describedby={hintId}
          rows={rows}
          spellCheck={false}
          className={`w-full min-w-0 resize-y px-3 py-2.5 font-mono text-sm leading-relaxed outline-none ${box}`}
          {...area}
        />
      )}
    </Labelled>
  )
}

type SelectFieldProps = SelectHTMLAttributes<HTMLSelectElement> & {
  label: string
  hint?: ReactNode
  options: readonly { value: string; label: string }[]
}

export function SelectField({ label, hint, options, className = '', ...select }: SelectFieldProps) {
  return (
    <Labelled label={label} hint={hint} className={className}>
      {(id, hintId) => (
        <select
          id={id}
          aria-describedby={hintId}
          className={`min-h-11 w-full min-w-0 px-2.5 text-sm outline-none ${frame}`}
          {...select}
        >
          {options.map((option) => (
            <option key={option.value} value={option.value}>
              {option.label}
            </option>
          ))}
        </select>
      )}
    </Labelled>
  )
}

type KeyValueEditorProps = {
  label: string
  hint?: ReactNode
  value: Record<string, string> | undefined
  onChange: (value: Record<string, string>) => void
  readOnly?: boolean
  keyLabel: string
  valueLabel: string
}

/** Name/value pairs (query parameters, headers, variables), kept in the order they were written. */
export function KeyValueEditor({ label, hint, value, onChange, readOnly, keyLabel, valueLabel }: KeyValueEditorProps) {
  const { t } = useTranslation()
  const rows = Object.entries(value ?? {})
  const commit = (next: [string, string][]) => onChange(Object.fromEntries(next))

  return (
    <fieldset className="flex min-w-0 flex-col gap-1.5">
      <legend className="mb-1.5 text-sm font-semibold">{label}</legend>
      {hint && <p className="-mt-1.5 mb-1 text-xs text-pretty text-ink-muted">{hint}</p>}
      {rows.length === 0 && <p className="text-sm text-ink-muted">{t('connector.common.none')}</p>}
      {rows.map(([key, text], index) => (
        <div key={index} className="grid grid-cols-[minmax(0,2fr)_minmax(0,3fr)_auto] gap-1.5">
          <input
            aria-label={`${keyLabel} ${index + 1}`}
            value={key}
            readOnly={readOnly}
            spellCheck={false}
            onChange={(event) => commit(rows.map((row, at) => (at === index ? [event.target.value, row[1]] : row)))}
            className={`min-h-11 min-w-0 px-3 font-mono text-sm outline-none ${box}`}
          />
          <input
            aria-label={`${valueLabel} ${index + 1}`}
            value={text}
            readOnly={readOnly}
            spellCheck={false}
            onChange={(event) => commit(rows.map((row, at) => (at === index ? [row[0], event.target.value] : row)))}
            className={`min-h-11 min-w-0 px-3 font-mono text-sm outline-none ${box}`}
          />
          {!readOnly && (
            <button
              type="button"
              aria-label={t('connector.common.removeRow', { name: key || index + 1 })}
              onClick={() => commit(rows.filter((_, at) => at !== index))}
              className="grid size-11 place-items-center text-ink-muted hover:bg-paper hover:text-ink"
            >
              <X aria-hidden className="size-4" strokeWidth={2} />
            </button>
          )}
        </div>
      ))}
      {!readOnly && (
        <button
          type="button"
          onClick={() => onChange({ ...value, [nextName(value)]: '' })}
          className="inline-flex min-h-11 items-center gap-1.5 self-start text-sm font-semibold underline decoration-rule hover:decoration-ink"
        >
          <Plus aria-hidden className="size-4" strokeWidth={2} />
          {t('connector.common.addRow')}
        </button>
      )}
    </fieldset>
  )
}

function nextName(value: Record<string, string> | undefined) {
  let index = 1
  while (value && `name${index}` in value) index++
  return `name${index}`
}
