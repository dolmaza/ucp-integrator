import { useState, type ChangeEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Sheet } from '@/components/Sheet'
import { Stamp } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import { useCurrentAdmin } from '@/features/auth'
import type { StoreSettings } from '../api/storeApi'
import { useSaveStoreSettings, useStoreSettings } from '../api/storeQueries'
import { canManageStore, isStale, saveErrorKey } from '../model/errors'
import {
  checkProfile,
  settingsChanged,
  toSettingsDraft,
  toSettingsInput,
  type ProfileField,
  type SettingsDraft,
} from '../model/settings'
import { BuyerFieldsSheet } from './BuyerFieldsSheet'
import { PageHeading, ReadOnlyNote } from '@/components/PageHeading'
import { SaveBar } from './SaveBar'

export function StoreSettingsPage() {
  const { t } = useTranslation()
  const settings = useStoreSettings()

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8">
      <PageHeading title={t('store.settings.title')} lede={t('store.settings.lede')} />
      {settings.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('store.loading')}
        </p>
      ) : settings.isError ? (
        <Alert>{t('store.errors.load')}</Alert>
      ) : (
        <SettingsForm key={settings.data.revision} saved={settings.data} onReload={() => void settings.refetch()} />
      )}
    </div>
  )
}

function SettingsForm({ saved, onReload }: { saved: StoreSettings; onReload: () => void }) {
  const { t } = useTranslation()
  const admin = useCurrentAdmin()
  const canEdit = canManageStore(admin.data?.roles ?? [])
  const save = useSaveStoreSettings()
  const [draft, setDraft] = useState<SettingsDraft | null>(null)
  const [checked, setChecked] = useState(false)
  const form = draft ?? toSettingsDraft(saved)
  const dirty = draft !== null && settingsChanged(draft, saved)
  const problems = checked ? checkProfile(form) : {}

  const edit = (change: Partial<SettingsDraft>) => {
    save.reset()
    setDraft({ ...form, ...change })
  }

  const revert = () => {
    save.reset()
    setChecked(false)
    setDraft(null)
  }

  const submit = () => {
    setChecked(true)
    if (Object.keys(checkProfile(form)).length > 0) {
      document.querySelector<HTMLInputElement>('[aria-invalid="true"]')?.focus()
      return
    }
    save.mutate(toSettingsInput(form), { onSuccess: () => revert() })
  }

  const field = (name: ProfileField) => ({
    value: form[name],
    readOnly: !canEdit,
    error: problems[name] && t(`store.settings.problems.${problems[name]}`),
    onChange: (event: ChangeEvent<HTMLInputElement>) => edit({ [name]: event.target.value }),
  })

  return (
    <>
      {!canEdit && <ReadOnlyNote>{t('store.readOnly')}</ReadOnlyNote>}

      <Sheet
        title={t('store.settings.profile')}
        intro={t('store.settings.profileIntro')}
        actions={saved.revision === 0 ? <Stamp tone="void">{t('store.stamps.defaults')}</Stamp> : undefined}
      >
        <form
          noValidate
          onSubmit={(event) => {
            event.preventDefault()
            if (canEdit && dirty) submit()
          }}
          className="grid gap-5 px-5 py-5 sm:px-6 md:grid-cols-[minmax(0,1fr)_10rem]"
        >
          <TextField label={t('store.settings.name')} maxLength={100} autoComplete="organization" {...field('name')} />
          <TextField
            label={t('store.settings.currency')}
            hint={t('store.settings.currencyHint')}
            maxLength={3}
            autoComplete="off"
            spellCheck={false}
            className="[&_input]:font-mono [&_input]:uppercase"
            {...field('currency')}
          />
          <TextField
            label={t('store.settings.storefrontUrl')}
            hint={t('store.settings.storefrontUrlHint')}
            type="url"
            inputMode="url"
            placeholder="https://"
            className="md:col-span-2"
            {...field('storefrontUrl')}
          />
          <TextField
            label={t('store.settings.termsUrl')}
            type="url"
            inputMode="url"
            placeholder="https://"
            className="md:col-span-2"
            {...field('termsUrl')}
          />
          <TextField
            label={t('store.settings.privacyUrl')}
            type="url"
            inputMode="url"
            placeholder="https://"
            className="md:col-span-2"
            {...field('privacyUrl')}
          />
          <button type="submit" hidden aria-hidden tabIndex={-1} />
        </form>
      </Sheet>

      <BuyerFieldsSheet
        value={form.buyerFields}
        onChange={(buyerFields) => edit({ buyerFields })}
        readOnly={!canEdit}
      />

      {dirty && (
        <SaveBar
          subject={t('store.settings.subject')}
          saving={save.isPending}
          stale={isStale(save.error)}
          error={save.error ? t(saveErrorKey(save.error)) : null}
          onSave={submit}
          onRevert={revert}
          onReload={() => {
            revert()
            onReload()
          }}
        />
      )}
    </>
  )
}
