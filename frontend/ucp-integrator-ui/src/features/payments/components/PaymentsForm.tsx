import { CircleAlert } from 'lucide-react'
import { useState, type FormEvent, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { CodeArea } from '@/components/Fields'
import { Sheet } from '@/components/Sheet'
import { Stamp, type StampTone } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import { formatMoney } from '@/features/store'
import type { PaymentPath, PaymentSettings } from '../api/paymentsApi'
import { useSavePaymentSettings } from '../api/paymentsQueries'
import {
  checkDraft,
  draftChanged,
  isStale,
  maxCategories,
  paymentPaths,
  paymentsErrorKey,
  pathState,
  statusOf,
  toDraft,
  toInput,
  type PathState,
  type PaymentsDraft,
  type WalletDraft,
  mandateChoicePaths,
} from '../model/payments'

type PaymentsFormProps = { saved: PaymentSettings; canEdit: boolean; onReload: () => void }

const tones = { advertised: 'cleared', off: 'void', unsupported: 'refused', notOffered: 'pending' } satisfies Record<
  PathState,
  StampTone
>

/**
 * How buyers pay, in one form: the paths agents are offered, then the guardrails on the one path that charges a
 * buyer who is not there. Each path's stamp says what agents see now, not what the form would make them see.
 */
export function PaymentsForm({ saved, canEdit, onReload }: PaymentsFormProps) {
  const { t, i18n } = useTranslation()
  const save = useSavePaymentSettings()
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })
  const [draft, setDraft] = useState<PaymentsDraft>(() => toDraft(saved))
  const [checked, setChecked] = useState(false)
  const problems = checked ? checkDraft(draft, saved) : {}
  const dirty = draftChanged(draft, saved)
  const stale = isStale(save.error)
  const accepted = saved.savedCard.liabilityAcceptedAt

  const edit = (change: Partial<PaymentsDraft>) => {
    save.reset()
    setDraft({ ...draft, ...change })
  }
  const toggle = (path: PaymentPath, on: boolean) => edit({ enabled: { ...draft.enabled, [path]: on } })
  const requireMandate = (path: PaymentPath, on: boolean) =>
    edit({ needsMandate: { ...draft.needsMandate, [path]: on } })
  const editWallet = (change: Partial<WalletDraft>) => edit({ wallet: { ...draft.wallet, ...change } })

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setChecked(true)
    if (Object.keys(checkDraft(draft, saved)).length > 0) {
      requestAnimationFrame(() => document.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus())
      return
    }
    save.mutate(toInput(draft, saved.revision))
  }

  const money = (minor: number) => formatMoney(minor, saved.currency, i18n.language)

  return (
    <form noValidate onSubmit={submit} className="flex flex-col gap-8">
      <Sheet
        title={t('payments.paths.title')}
        intro={t('payments.paths.intro')}
        actions={
          saved.revision === 0 || !saved.updatedAt ? (
            <Stamp tone="void">{t('payments.defaults')}</Stamp>
          ) : (
            <span className="text-sm text-ink-muted tabular-nums">
              {t('payments.savedAt', { when: dates.format(new Date(saved.updatedAt)) })}
            </span>
          )
        }
      >
        <fieldset disabled={!canEdit} className="min-w-0">
          <legend className="sr-only">{t('payments.paths.legend')}</legend>
          <ul>
            {paymentPaths.map((path) => {
              const status = statusOf(saved, path)
              const state = pathState(status)
              return (
                <li key={path} className="border-b border-rule-soft last:border-b-0">
                  <div className="grid grid-cols-[minmax(0,1fr)_auto] items-start gap-x-4 px-5 py-4 sm:px-6">
                    <label className="grid grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1 has-enabled:cursor-pointer">
                      <input
                        type="checkbox"
                        checked={draft.enabled[path]}
                        onChange={(event) => toggle(path, event.target.checked)}
                        className="mt-0.5 size-4 shrink-0"
                      />
                      <span className="text-sm font-semibold">{t(`payments.paths.${path}.title`)}</span>
                      <span className="col-start-2 max-w-[62ch] text-sm text-pretty text-ink-muted">
                        {t(`payments.paths.${path}.detail`)}
                      </span>
                      {status.handlerName && state === 'advertised' && (
                        <span className="col-start-2 font-mono text-xs break-all text-ink-muted">
                          {status.handlerName}
                        </span>
                      )}
                    </label>
                    <span className="pt-0.5" title={t(`payments.state.${state}Detail`)}>
                      <Stamp tone={tones[state]}>{t(`payments.state.${state}`)}</Stamp>
                      <span className="sr-only">{t(`payments.state.${state}Detail`)}</span>
                    </span>
                  </div>
                  {draft.enabled[path] && mandateChoicePaths.includes(path) && (
                    <label className="grid grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1 px-5 pb-4 pl-12 has-enabled:cursor-pointer sm:px-6 sm:pl-13">
                      <input
                        type="checkbox"
                        checked={draft.needsMandate[path]}
                        onChange={(event) => requireMandate(path, event.target.checked)}
                        className="mt-0.5 size-4 shrink-0"
                      />
                      <span className="text-sm">{t('payments.paths.mandate.label')}</span>
                      <span className="col-start-2 max-w-[62ch] text-sm text-pretty text-ink-muted">
                        {t('payments.paths.mandate.hint')}
                      </span>
                    </label>
                  )}
                  {path === 'walletToken' && draft.enabled.walletToken && (
                    <WalletHandler
                      described={saved.wallet !== null}
                      wallet={draft.wallet}
                      readOnly={!canEdit}
                      problems={problems}
                      onChange={editWallet}
                    />
                  )}
                </li>
              )
            })}
          </ul>
        </fieldset>
      </Sheet>

      <Sheet
        title={t('payments.savedCard.title')}
        intro={t('payments.savedCard.intro')}
        actions={
          <Stamp tone={tones[pathState(statusOf(saved, 'savedToken'))]}>
            {t(`payments.state.${pathState(statusOf(saved, 'savedToken'))}`)}
          </Stamp>
        }
      >
        {draft.enabled.savedToken ? (
          <fieldset disabled={!canEdit} className="flex min-w-0 flex-col gap-6 px-5 py-5 sm:px-6">
            <legend className="sr-only">{t('payments.savedCard.title')}</legend>
            <div className="grid gap-5 sm:grid-cols-2">
              <TextField
                label={t('payments.savedCard.maxPerOrder')}
                hint={t('payments.savedCard.maxPerOrderHint')}
                inputMode="decimal"
                autoComplete="off"
                readOnly={!canEdit}
                className="[&_input]:text-right [&_input]:tabular-nums"
                value={draft.maxPerOrder}
                error={problems.maxPerOrder && t('payments.savedCard.amountInvalid')}
                onChange={(event) => edit({ maxPerOrder: event.target.value })}
                trailing={<Unit>{saved.currency}</Unit>}
              />
              <TextField
                label={t('payments.savedCard.maxPerDay')}
                hint={t('payments.savedCard.maxPerDayHint')}
                inputMode="decimal"
                autoComplete="off"
                readOnly={!canEdit}
                className="[&_input]:text-right [&_input]:tabular-nums"
                value={draft.maxPerDay}
                error={problems.maxPerDay && t('payments.savedCard.dailyInvalid')}
                onChange={(event) => edit({ maxPerDay: event.target.value })}
                trailing={<Unit>{saved.currency}</Unit>}
              />
            </div>
            <TextField
              label={t('payments.savedCard.categories')}
              hint={t('payments.savedCard.categoriesHint', { max: maxCategories })}
              autoComplete="off"
              spellCheck={false}
              readOnly={!canEdit}
              value={draft.categories}
              placeholder={t('payments.savedCard.categoriesAny')}
              onChange={(event) => edit({ categories: event.target.value })}
            />
            {accepted ? (
              <p className="border border-rule-soft bg-paper px-4 py-3 text-sm text-pretty">
                {t('payments.savedCard.liability.accepted', { when: dates.format(new Date(accepted)) })}
              </p>
            ) : (
              <Liability
                checked={draft.acceptLiability}
                invalid={problems.liability}
                limits={
                  draft.maxPerOrder && draft.maxPerDay
                    ? { perOrder: draft.maxPerOrder, perDay: draft.maxPerDay, currency: saved.currency }
                    : undefined
                }
                onChange={(acceptLiability) => edit({ acceptLiability })}
              />
            )}
          </fieldset>
        ) : (
          <p className="px-5 py-5 text-sm text-pretty text-ink-muted sm:px-6">
            {saved.savedCard.maxPerOrderMinor > 0
              ? t('payments.savedCard.offWithLimits', {
                  perOrder: money(saved.savedCard.maxPerOrderMinor),
                  perDay: money(saved.savedCard.maxPerDayMinor),
                })
              : t('payments.savedCard.offDetail')}
          </p>
        )}
      </Sheet>

      {canEdit && (
        <div className="flex flex-col gap-3">
          {save.isError && <Alert>{t(stale ? 'payments.errors.stale' : paymentsErrorKey(save.error))}</Alert>}
          <div className="flex flex-wrap items-center gap-2">
            {stale ? (
              <Button onClick={onReload}>{t('payments.reload')}</Button>
            ) : (
              <Button type="submit" disabled={!dirty || save.isPending}>
                {save.isPending ? t('payments.saving') : t('payments.save')}
              </Button>
            )}
            {dirty && !save.isPending && (
              <Button
                variant="quiet"
                onClick={() => {
                  setChecked(false)
                  setDraft(toDraft(saved))
                }}
              >
                {t('payments.revert')}
              </Button>
            )}
          </div>
        </div>
      )}
    </form>
  )
}

type WalletHandlerProps = {
  /** A handler is already saved: show it as one line until someone opens it, or a field is wrong. */
  described: boolean
  wallet: WalletDraft
  readOnly: boolean
  problems: ReturnType<typeof checkDraft>
  onChange: (change: Partial<WalletDraft>) => void
}

/** The handler declaration agents receive for the wallet: who processes the token, and its configuration. */
function WalletHandler({ described, wallet, readOnly, problems, onChange }: WalletHandlerProps) {
  const { t } = useTranslation()
  const [open, setOpen] = useState(!described)
  const mono = '[&_input]:font-mono [&_input]:text-sm'
  const wrong = Boolean(
    problems.walletName ||
    problems.walletVersion ||
    problems.walletSpecUrl ||
    problems.walletSchemaUrl ||
    problems.walletConfig,
  )

  if (!open && !wrong) {
    return (
      <div className="mx-5 mb-5 flex flex-wrap items-center justify-between gap-x-4 gap-y-2 border border-rule-soft bg-paper px-4 py-3 sm:mx-6">
        <p className="min-w-0 text-sm">
          <span className="font-semibold">{t('payments.wallet.summary')}</span>{' '}
          <span className="font-mono break-all text-ink-muted tabular-nums">
            {wallet.name} · {wallet.version}
          </span>
        </p>
        <Button variant="quiet" onClick={() => setOpen(true)}>
          {t(readOnly ? 'payments.wallet.show' : 'payments.wallet.edit')}
        </Button>
      </div>
    )
  }

  return (
    <div className="mx-5 mb-5 flex flex-col gap-5 border border-rule-soft bg-paper px-4 py-4 sm:mx-6">
      <p className="max-w-[70ch] text-sm text-pretty text-ink-muted">{t('payments.wallet.intro')}</p>
      <div className="grid gap-5 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)]">
        <TextField
          label={t('payments.wallet.name')}
          hint={t('payments.wallet.nameHint')}
          spellCheck={false}
          autoComplete="off"
          readOnly={readOnly}
          className={mono}
          value={wallet.name}
          error={problems.walletName && t('payments.wallet.nameInvalid')}
          onChange={(event) => onChange({ name: event.target.value })}
        />
        <TextField
          label={t('payments.wallet.version')}
          hint={t('payments.wallet.versionHint')}
          spellCheck={false}
          autoComplete="off"
          readOnly={readOnly}
          className={`${mono} [&_input]:tabular-nums`}
          value={wallet.version}
          error={problems.walletVersion && t('payments.wallet.versionInvalid')}
          onChange={(event) => onChange({ version: event.target.value })}
        />
      </div>
      <TextField
        label={t('payments.wallet.specUrl')}
        type="url"
        spellCheck={false}
        autoComplete="off"
        readOnly={readOnly}
        className={mono}
        value={wallet.specUrl}
        error={problems.walletSpecUrl && t('payments.wallet.urlInvalid')}
        onChange={(event) => onChange({ specUrl: event.target.value })}
      />
      <TextField
        label={t('payments.wallet.schemaUrl')}
        type="url"
        spellCheck={false}
        autoComplete="off"
        readOnly={readOnly}
        className={mono}
        value={wallet.schemaUrl}
        error={problems.walletSchemaUrl && t('payments.wallet.urlInvalid')}
        onChange={(event) => onChange({ schemaUrl: event.target.value })}
      />
      <div className="flex flex-col gap-1.5">
        <CodeArea
          label={t('payments.wallet.config')}
          hint={t('payments.wallet.configHint')}
          rows={5}
          readOnly={readOnly}
          aria-invalid={problems.walletConfig ? true : undefined}
          value={wallet.configJson}
          onChange={(event) => onChange({ configJson: event.target.value })}
        />
        {problems.walletConfig && <FieldError>{t('payments.wallet.configInvalid')}</FieldError>}
      </div>
    </div>
  )
}

type LiabilityProps = {
  checked: boolean
  invalid?: true
  limits?: { perOrder: string; perDay: string; currency: string }
  onChange: (checked: boolean) => void
}

/** The one-time acceptance: the store, not the gateway, answers for charges an agent makes on a saved card. */
function Liability({ checked, invalid, limits, onChange }: LiabilityProps) {
  const { t } = useTranslation()
  return (
    <div className={`flex flex-col gap-3 border px-4 py-4 ${invalid ? 'border-refused' : 'border-rule'}`}>
      <h3 className="text-sm font-semibold">{t('payments.savedCard.liability.title')}</h3>
      <ul className="flex list-disc flex-col gap-1.5 pl-5 text-sm text-pretty marker:text-ink-muted">
        <li>{t('payments.savedCard.liability.terms1')}</li>
        <li>{t('payments.savedCard.liability.terms2')}</li>
        <li>{t('payments.savedCard.liability.terms3')}</li>
      </ul>
      <label className="grid grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 has-enabled:cursor-pointer">
        <input
          type="checkbox"
          checked={checked}
          aria-invalid={invalid ? true : undefined}
          onChange={(event) => onChange(event.target.checked)}
          className="mt-0.5 size-4 shrink-0"
        />
        <span className="text-sm font-semibold text-pretty">
          {limits
            ? t('payments.savedCard.liability.acceptWithLimits', limits)
            : t('payments.savedCard.liability.accept')}
        </span>
      </label>
      {invalid && <FieldError>{t('payments.savedCard.liability.required')}</FieldError>}
    </div>
  )
}

function FieldError({ children }: { children: ReactNode }) {
  return (
    <p className="flex items-start gap-1.5 text-sm text-refused">
      <CircleAlert aria-hidden className="mt-0.5 size-4 shrink-0" strokeWidth={2} />
      {children}
    </p>
  )
}

function Unit({ children }: { children: string }) {
  return <span className="flex items-center pr-3 text-sm whitespace-nowrap text-ink-muted">{children}</span>
}
