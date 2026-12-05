import { ArrowDown, ArrowUp, Plus, X } from 'lucide-react'
import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import type { ErrorRule } from '../../api/connectorApi'
import { CodeInput, SelectField } from '@/components/Fields'
import { Sheet } from '@/components/Sheet'
import { sectionId } from './sections'

const codes = [
  'notFound',
  'invalidInput',
  'outOfStock',
  'discountInvalid',
  'paymentDeclined',
  'conflict',
  'unauthorized',
  'rateLimited',
  'unavailable',
  'unknown',
] as const
const operators = ['exists', 'missing', 'equalTo', 'notEqualTo'] as const

type ErrorRulesEditorProps = {
  rules: readonly ErrorRule[]
  onChange: (rules: ErrorRule[]) => void
  readOnly: boolean
}

/**
 * How the platform's failures become canonical errors. Rules are checked top to bottom and the first
 * match wins, so the order is part of the meaning: specific conditions above the catch-alls.
 */
export function ErrorRulesEditor({ rules, onChange, readOnly }: ErrorRulesEditorProps) {
  const { t } = useTranslation()
  const set = (index: number, rule: ErrorRule) => onChange(rules.map((r, at) => (at === index ? rule : r)))
  const move = (index: number, by: -1 | 1) => {
    const next = [...rules]
    const [rule] = next.splice(index, 1)
    if (rule) next.splice(index + by, 0, rule)
    onChange(next)
  }

  return (
    <Sheet
      flush
      id={sectionId('errors')}
      level={3}
      title={t('connector.errorRules.title')}
      intro={t('connector.errorRules.intro')}
    >
      {rules.length === 0 && (
        <p className="px-5 py-4 text-sm text-ink-muted sm:px-6">{t('connector.errorRules.none')}</p>
      )}
      <ol className="flex flex-col">
        {rules.map((rule, index) => (
          <li
            key={index}
            className="grid grid-cols-[2rem_minmax(0,1fr)] gap-x-2 border-b border-rule-soft px-5 py-4 last:border-0 sm:px-6"
          >
            <span className="pt-[1.625rem] text-lg leading-11 font-extrabold tabular-nums [font-stretch:75%]">
              {index + 1}
            </span>
            <fieldset className="flex min-w-0 flex-col gap-3">
              <legend className="sr-only">{t('connector.errorRules.rule', { number: index + 1 })}</legend>
              <div
                className={`grid gap-3 ${readOnly ? 'sm:grid-cols-[7rem_minmax(0,1fr)_minmax(0,1fr)]' : 'sm:grid-cols-[7rem_minmax(0,1fr)_minmax(0,1fr)_auto]'}`}
              >
                <CodeInput
                  label={t('connector.errorRules.status')}
                  hint={index === 0 ? t('connector.errorRules.statusHint') : undefined}
                  value={rule.status}
                  readOnly={readOnly}
                  onChange={(event) => set(index, { ...rule, status: event.target.value })}
                />
                <SelectField
                  label={t('connector.errorRules.code')}
                  value={rule.code ?? 'unknown'}
                  disabled={readOnly}
                  options={codes.map((code) => ({ value: code, label: t(`connector.errorCodes.${code}`) }))}
                  onChange={(event) => set(index, { ...rule, code: event.target.value as ErrorRule['code'] })}
                />
                <CodeInput
                  label={t('connector.errorRules.message')}
                  value={rule.message ?? ''}
                  placeholder="{{ root.message }}"
                  readOnly={readOnly}
                  onChange={(event) => set(index, { ...rule, message: event.target.value || null })}
                />
                {!readOnly && (
                  <div className="flex gap-1 sm:mt-[1.625rem] sm:self-start">
                    <IconButton
                      label={t('connector.errorRules.moveUp', { number: index + 1 })}
                      disabled={index === 0}
                      onClick={() => move(index, -1)}
                    >
                      <ArrowUp aria-hidden className="size-4" strokeWidth={2} />
                    </IconButton>
                    <IconButton
                      label={t('connector.errorRules.moveDown', { number: index + 1 })}
                      disabled={index === rules.length - 1}
                      onClick={() => move(index, 1)}
                    >
                      <ArrowDown aria-hidden className="size-4" strokeWidth={2} />
                    </IconButton>
                    <IconButton
                      label={t('connector.errorRules.remove', { number: index + 1 })}
                      onClick={() => onChange(rules.filter((_, at) => at !== index))}
                    >
                      <X aria-hidden className="size-4" strokeWidth={2} />
                    </IconButton>
                  </div>
                )}
              </div>
              {rule.when ? (
                <div className="grid gap-3 border-l border-dashed border-rule pl-3 sm:grid-cols-[minmax(0,1fr)_10rem_minmax(0,1fr)_auto]">
                  <CodeInput
                    label={t('connector.errorRules.when')}
                    value={rule.when.path}
                    placeholder="$.code"
                    readOnly={readOnly}
                    onChange={(event) =>
                      rule.when && set(index, { ...rule, when: { ...rule.when, path: event.target.value } })
                    }
                  />
                  <SelectField
                    label={t('connector.errorRules.operator')}
                    value={rule.when.operator ?? 'equalTo'}
                    disabled={readOnly}
                    options={operators.map((op) => ({ value: op, label: t(`connector.errorRules.operators.${op}`) }))}
                    onChange={(event) =>
                      rule.when &&
                      set(index, {
                        ...rule,
                        when: { ...rule.when, operator: event.target.value as (typeof operators)[number] },
                      })
                    }
                  />
                  {rule.when.operator === 'exists' || rule.when.operator === 'missing' ? (
                    <span />
                  ) : (
                    <CodeInput
                      label={t('connector.errorRules.value')}
                      value={rule.when.value ?? ''}
                      readOnly={readOnly}
                      onChange={(event) =>
                        rule.when && set(index, { ...rule, when: { ...rule.when, value: event.target.value } })
                      }
                    />
                  )}
                  {!readOnly && (
                    <button
                      type="button"
                      onClick={() => set(index, { ...rule, when: null })}
                      className="min-h-11 self-end justify-self-start text-sm underline decoration-rule hover:decoration-ink"
                    >
                      {t('connector.errorRules.removeCondition')}
                    </button>
                  )}
                </div>
              ) : (
                !readOnly && (
                  <button
                    type="button"
                    onClick={() => set(index, { ...rule, when: { path: '$.code', operator: 'equalTo', value: '' } })}
                    className="inline-flex min-h-11 items-center gap-1.5 self-start text-sm underline decoration-rule hover:decoration-ink"
                  >
                    <Plus aria-hidden className="size-4" strokeWidth={2} />
                    {t('connector.errorRules.addCondition')}
                  </button>
                )
              )}
            </fieldset>
          </li>
        ))}
      </ol>
      {!readOnly && (
        <div className="border-t border-rule-soft px-5 py-3 sm:px-6">
          <button
            type="button"
            onClick={() => onChange([...rules, { status: '4xx', code: 'invalidInput', message: '{{ root.message }}' }])}
            className="inline-flex min-h-11 items-center gap-1.5 text-sm font-semibold underline decoration-rule hover:decoration-ink"
          >
            <Plus aria-hidden className="size-4" strokeWidth={2} />
            {t('connector.errorRules.add')}
          </button>
        </div>
      )}
    </Sheet>
  )
}

function IconButton({
  label,
  disabled,
  onClick,
  children,
}: {
  label: string
  disabled?: boolean
  onClick: () => void
  children: ReactNode
}) {
  return (
    <button
      type="button"
      aria-label={label}
      disabled={disabled}
      onClick={onClick}
      className="grid size-11 place-items-center border border-rule text-ink-muted hover:border-navy-700 hover:text-ink disabled:opacity-40"
    >
      {children}
    </button>
  )
}
