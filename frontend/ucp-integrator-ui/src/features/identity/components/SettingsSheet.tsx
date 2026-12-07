import { useId, useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import { TextField } from '@/components/TextField'
import type { IdentitySettings } from '../api/identityApi'
import { useSaveIdentitySettings } from '../api/identityQueries'
import {
  bounds,
  checkDraft,
  draftChanged,
  identityErrorKey,
  isStale,
  otpFields,
  toDraft,
  toInput,
  limitFields,
  tokenFields,
  type NumberField,
  type SettingsDraft,
} from '../model/identity'
import { Choice, Choices, Unit } from './Choice'

type SettingsSheetProps = { saved: IdentitySettings; canEdit: boolean; onReload: () => void }

/** Whether agents may link shoppers, and the rules of the sign-in they send them to. */
export function SettingsSheet({ saved, canEdit, onReload }: SettingsSheetProps) {
  const { t } = useTranslation()
  const save = useSaveIdentitySettings()
  const [draft, setDraft] = useState<SettingsDraft>(() => toDraft(saved))
  const [checked, setChecked] = useState(false)
  const problems = checked ? checkDraft(draft) : {}
  const dirty = draftChanged(draft, saved)
  const stale = isStale(save.error)
  const notifyId = useId()

  const edit = (change: Partial<SettingsDraft>) => {
    save.reset()
    setDraft({ ...draft, ...change })
  }

  const submit = (event: FormEvent) => {
    event.preventDefault()
    setChecked(true)
    if (Object.keys(checkDraft(draft)).length > 0) {
      requestAnimationFrame(() => document.querySelector<HTMLInputElement>('[aria-invalid="true"]')?.focus())
      return
    }
    save.mutate(toInput(draft, saved.revision))
  }

  const number = (field: NumberField) => (
    <TextField
      key={field}
      label={t(`identity.settings.${field}`)}
      inputMode="numeric"
      autoComplete="off"
      readOnly={!canEdit}
      className="[&_input]:text-right [&_input]:tabular-nums"
      value={draft[field]}
      error={problems[field] && t('identity.settings.outOfBounds', bounds[field])}
      onChange={(event) => edit({ [field]: event.target.value })}
      trailing={<Unit>{t(`identity.settings.units.${field}`)}</Unit>}
    />
  )

  return (
    <Sheet title={t('identity.settings.title')} intro={t('identity.settings.intro')}>
      <form noValidate onSubmit={submit} className="flex flex-col gap-6 px-5 py-5 sm:px-6">
        <Choices legend={t('identity.settings.switch.legend')} disabled={!canEdit}>
          {([true, false] as const).map((value) => (
            <Choice
              key={String(value)}
              name="enabled"
              checked={draft.enabled === value}
              onSelect={() => edit({ enabled: value })}
              title={t(`identity.settings.switch.${value ? 'on' : 'off'}`)}
              detail={t(`identity.settings.switch.${value ? 'onDetail' : 'offDetail'}`)}
            />
          ))}
        </Choices>

        <TextField
          label={t('identity.settings.sender')}
          hint={t('identity.settings.senderHint')}
          autoComplete="off"
          spellCheck={false}
          maxLength={15}
          readOnly={!canEdit}
          className="sm:max-w-sm"
          value={draft.smsSender}
          error={
            problems.smsSender &&
            t(draft.smsSender.trim() ? 'identity.settings.senderInvalid' : 'identity.settings.senderRequired')
          }
          onChange={(event) => edit({ smsSender: event.target.value })}
        />

        <TextField
          label={t('identity.settings.emailSender')}
          hint={t('identity.settings.emailSenderHint')}
          type="email"
          autoComplete="off"
          spellCheck={false}
          maxLength={254}
          readOnly={!canEdit}
          className="sm:max-w-sm"
          value={draft.emailSender}
          error={
            problems.emailSender &&
            t(
              draft.emailSender.trim()
                ? 'identity.settings.emailSenderInvalid'
                : 'identity.settings.emailSenderRequired',
            )
          }
          onChange={(event) => edit({ emailSender: event.target.value })}
        />

        <fieldset className="flex flex-col gap-3">
          <legend className="mb-1.5 text-sm font-semibold">{t('identity.settings.codes')}</legend>
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">{otpFields.map(number)}</div>
        </fieldset>

        <fieldset className="flex flex-col gap-3">
          <legend className="mb-1.5 text-sm font-semibold">{t('identity.settings.limits')}</legend>
          <p className="max-w-prose text-sm text-pretty text-ink-muted">{t('identity.settings.limitsIntro')}</p>
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
            {limitFields.map(number)}
            <TextField
              label={t('identity.settings.allowedCountryCodes')}
              hint={t('identity.settings.allowedCountryCodesHint')}
              inputMode="numeric"
              autoComplete="off"
              readOnly={!canEdit}
              value={draft.allowedCountryCodes}
              error={problems.allowedCountryCodes && t('identity.settings.allowedCountryCodesInvalid')}
              onChange={(event) => edit({ allowedCountryCodes: event.target.value })}
            />
          </div>
        </fieldset>

        <fieldset className="flex flex-col gap-3">
          <legend className="mb-1.5 text-sm font-semibold">{t('identity.settings.tokens')}</legend>
          <div className="grid gap-5 sm:grid-cols-2 lg:grid-cols-3">{tokenFields.map(number)}</div>
        </fieldset>

        <div className="flex items-start gap-3">
          <input
            id={notifyId}
            type="checkbox"
            aria-describedby={`${notifyId}-detail`}
            className="mt-0.5 size-4 shrink-0"
            disabled={!canEdit}
            checked={draft.notifySavedCardCharges}
            onChange={(event) => edit({ notifySavedCardCharges: event.target.checked })}
          />
          <div className="text-sm">
            <label htmlFor={notifyId} className="font-semibold has-enabled:cursor-pointer">
              {t('identity.settings.notify')}
            </label>
            <p id={`${notifyId}-detail`} className="mt-0.5 text-pretty text-ink-muted">
              {t('identity.settings.notifyDetail')}
            </p>
          </div>
        </div>

        {canEdit && (
          <div className="flex flex-col gap-3 border-t border-rule-soft pt-5">
            {save.isError && <Alert>{t(stale ? 'identity.errors.stale' : identityErrorKey(save.error))}</Alert>}
            <div className="flex flex-wrap items-center gap-2">
              {stale ? (
                <Button onClick={onReload}>{t('identity.settings.reload')}</Button>
              ) : (
                <Button type="submit" disabled={!dirty || save.isPending}>
                  {save.isPending ? t('identity.settings.saving') : t('identity.settings.save')}
                </Button>
              )}
              {dirty && !save.isPending && (
                <Button variant="quiet" onClick={() => setDraft(toDraft(saved))}>
                  {t('identity.settings.revert')}
                </Button>
              )}
            </div>
          </div>
        )}
      </form>
    </Sheet>
  )
}
