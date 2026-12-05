import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { PasswordField } from '@/components/PasswordField'
import { Sheet } from '@/components/Sheet'
import { Stamp } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import type { IdentitySettings } from '../api/identityApi'
import { useSendTestSms, useStoreBrevoKey } from '../api/identityQueries'
import { identityErrorKey } from '../model/identity'

/** Brevo: the API key goes into the vault and never comes back; a test text proves key and sender together. */
export function SmsSheet({ settings, canEdit }: { settings: IdentitySettings; canEdit: boolean }) {
  const { t, i18n } = useTranslation()
  const storeKey = useStoreBrevoKey()
  const test = useSendTestSms()
  const [key, setKey] = useState('')
  const [phone, setPhone] = useState('')

  const saveKey = (event: FormEvent) => {
    event.preventDefault()
    if (!key.trim()) return
    storeKey.mutate(key.trim(), { onSuccess: () => setKey('') })
  }

  const sendTest = (event: FormEvent) => {
    event.preventDefault()
    if (!phone.trim()) return
    test.mutate({ phone: phone.trim(), locale: i18n.language.startsWith('ka') ? 'ka' : 'en' })
  }

  const ready = settings.status.smsReady

  return (
    <Sheet
      title={t('identity.sms.title')}
      intro={t('identity.sms.intro')}
      actions={
        <Stamp tone={ready ? 'cleared' : 'void'}>{t(ready ? 'identity.sms.keyStored' : 'identity.sms.noKey')}</Stamp>
      }
    >
      <div className="grid gap-6 px-5 py-5 sm:px-6 md:grid-cols-2 md:gap-0 md:divide-x md:divide-rule-soft">
        <form noValidate onSubmit={saveKey} className="flex flex-col gap-3 md:pr-6">
          <PasswordField
            label={t(ready ? 'identity.sms.replaceKey' : 'identity.sms.key')}
            hint={t('identity.sms.keyHint')}
            autoComplete="off"
            disabled={!canEdit}
            value={key}
            onChange={(event) => {
              storeKey.reset()
              setKey(event.target.value)
            }}
          />
          {storeKey.isError && <Alert>{t(identityErrorKey(storeKey.error))}</Alert>}
          {storeKey.isSuccess && (
            <p role="status" className="text-sm text-cleared">
              {t('identity.sms.keySaved')}
            </p>
          )}
          {canEdit && (
            <Button
              type="submit"
              variant="secondary"
              className="self-start"
              disabled={!key.trim() || storeKey.isPending}
            >
              {t('identity.sms.saveKey')}
            </Button>
          )}
        </form>

        <form noValidate onSubmit={sendTest} className="flex flex-col gap-3 md:pl-6">
          <TextField
            label={t('identity.sms.testPhone')}
            hint={t('identity.sms.testHint')}
            type="tel"
            inputMode="tel"
            autoComplete="off"
            disabled={!canEdit || !ready || !settings.smsSender}
            value={phone}
            onChange={(event) => {
              test.reset()
              setPhone(event.target.value)
            }}
          />
          {test.isError && <Alert>{t(identityErrorKey(test.error))}</Alert>}
          {test.isSuccess && (
            <p role="status" className="text-sm text-pretty text-cleared">
              {t('identity.sms.sent')} <code className="font-mono text-xs text-ink">{test.data.reference}</code>
            </p>
          )}
          {canEdit && (
            <Button
              type="submit"
              variant="secondary"
              className="self-start"
              disabled={!phone.trim() || !ready || !settings.smsSender || test.isPending}
            >
              {test.isPending ? t('identity.sms.sending') : t('identity.sms.send')}
            </Button>
          )}
        </form>
      </div>
    </Sheet>
  )
}
