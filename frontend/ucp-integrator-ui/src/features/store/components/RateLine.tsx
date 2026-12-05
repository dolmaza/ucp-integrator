import { X } from 'lucide-react'
import { useId, type InputHTMLAttributes } from 'react'
import { useTranslation } from 'react-i18next'
import type { RateKind } from '../api/storeApi'
import type { RateDraft, RateField, RateProblems } from '../model/rates'

type RateLineProps = {
  id: string
  number: number
  rate: RateDraft
  currency: string
  problems: RateProblems
  readOnly: boolean
  onChange: (rate: RateDraft) => void
  onRemove: () => void
}

const kinds: readonly RateKind[] = ['delivery', 'pickup']

/** One shipping option: a numbered line of the rules form. */
export function RateLine({ id, number, rate, currency, problems, readOnly, onChange, onRemove }: RateLineProps) {
  const { t } = useTranslation()
  const headingId = useId()
  const title = rate.title.trim() || t('store.shipping.untitled')

  const input = (name: RateField, extra: InputHTMLAttributes<HTMLInputElement> = {}) => ({
    value: rate[name],
    readOnly,
    error: problems[name] && t(`store.shipping.problems.${problems[name]}`),
    onChange: (value: string) => onChange({ ...rate, [name]: value }),
    extra,
  })

  return (
    <li id={id} aria-labelledby={headingId} className="border-b border-rule last:border-b-0">
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2 px-5 pt-4 sm:px-6">
        <h3 id={headingId} className="order-1 flex min-w-0 flex-1 items-baseline gap-3 text-base font-bold">
          <span className="font-mono text-sm text-ink-muted tabular-nums">{String(number).padStart(2, '0')}</span>
          <span className="min-w-0 truncate">{title}</span>
        </h3>
        <fieldset className="order-3 flex w-full sm:order-2 sm:w-auto" disabled={readOnly}>
          <legend className="sr-only">{t('store.shipping.kind', { title })}</legend>
          {kinds.map((kind) => (
            <label
              key={kind}
              className={`-ml-px flex min-h-11 flex-1 items-center justify-center border px-4 sm:flex-none text-sm font-semibold transition-colors duration-150 first:ml-0 has-[:focus-visible]:outline-2 has-[:focus-visible]:outline-offset-2 has-[:focus-visible]:outline-navy-900 ${
                rate.kind === kind
                  ? 'relative z-10 border-navy-900 bg-navy-900 text-white'
                  : `border-rule bg-sheet text-ink ${readOnly ? '' : 'cursor-pointer hover:border-navy-700'}`
              }`}
            >
              <input
                type="radio"
                name={`${headingId}-kind`}
                value={kind}
                checked={rate.kind === kind}
                onChange={() => onChange({ ...rate, kind })}
                className="sr-only"
              />
              {t(`store.shipping.kinds.${kind}`)}
            </label>
          ))}
        </fieldset>
        {!readOnly && (
          <button
            type="button"
            aria-label={t('store.shipping.remove', { title })}
            onClick={onRemove}
            className="order-2 -mr-3 grid size-11 place-items-center text-ink-muted transition-colors sm:order-3 duration-150 hover:bg-paper hover:text-ink"
          >
            <X aria-hidden className="size-4" strokeWidth={2} />
          </button>
        )}
      </div>

      <div className="grid grid-cols-2 gap-x-4 gap-y-4 px-5 pt-3 pb-5 sm:px-6 md:grid-cols-6">
        <Field
          label={t('store.shipping.title')}
          className="col-span-2 md:col-span-4"
          {...input('title', { maxLength: 200 })}
        />
        <Field
          label={t('store.shipping.id')}
          hint={t('store.shipping.idHint')}
          mono
          className="col-span-2"
          {...input('id', { maxLength: 64, spellCheck: false, autoComplete: 'off' })}
        />
        <Field
          label={t('store.shipping.price', { currency })}
          className="md:col-span-2 md:self-start"
          numeric
          {...input('price', { inputMode: 'decimal', placeholder: '0.00' })}
        />
        <Field
          label={t('store.shipping.freeFrom', { currency })}
          hint={t('store.shipping.freeFromHint')}
          className="md:col-span-2"
          numeric
          {...input('freeFrom', { inputMode: 'decimal' })}
        />
        <Field
          label={t('store.shipping.estimate')}
          hint={t('store.shipping.estimateHint')}
          className="col-span-2"
          {...input('estimate', { maxLength: 200 })}
        />
        <Field
          label={t(rate.kind === 'pickup' ? 'store.shipping.pickupAreas' : 'store.shipping.areas')}
          hint={t('store.shipping.areasHint')}
          className={`col-span-2 ${rate.kind === 'pickup' ? 'md:col-span-3' : 'md:col-span-6'}`}
          {...input('areas')}
        />
        {rate.kind === 'pickup' && (
          <Field
            label={t('store.shipping.pickupAddress')}
            className="col-span-2 md:col-span-3"
            {...input('pickupAddress', { maxLength: 200 })}
          />
        )}
      </div>
    </li>
  )
}

type FieldProps = {
  label: string
  hint?: string
  error?: string | false
  value: string
  readOnly: boolean
  onChange: (value: string) => void
  extra: InputHTMLAttributes<HTMLInputElement>
  mono?: boolean
  numeric?: boolean
  className?: string
}

function Field({ label, hint, error, value, readOnly, onChange, extra, mono, numeric, className = '' }: FieldProps) {
  const id = useId()
  const described = [hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ') || undefined
  return (
    <div className={`flex min-w-0 flex-col gap-1.5 ${className}`}>
      <label htmlFor={id} className="text-sm font-semibold">
        {label}
      </label>
      <input
        id={id}
        value={value}
        readOnly={readOnly}
        aria-invalid={error ? true : undefined}
        aria-describedby={described}
        onChange={(event) => onChange(event.target.value)}
        className={`min-h-11 w-full min-w-0 border bg-sheet px-3 text-sm text-ink outline-none transition-colors duration-150 read-only:bg-paper focus:border-navy-900 ${
          error ? 'border-refused' : 'border-rule hover:border-navy-700 read-only:hover:border-rule'
        } ${mono ? 'font-mono' : ''} ${numeric ? 'text-right tabular-nums' : ''}`}
        {...extra}
      />
      {hint && (
        <p id={`${id}-hint`} className="text-xs text-pretty text-ink-muted">
          {hint}
        </p>
      )}
      {error && (
        <p id={`${id}-error`} className="text-sm text-refused">
          {error}
        </p>
      )}
    </div>
  )
}
