import { Link } from '@tanstack/react-router'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { PasswordField } from '@/components/PasswordField'
import { Stamp } from '@/components/Stamp'
import { TextField } from '@/components/TextField'
import { errorMessageKey } from '../api/errorMessageKey'
import { useBeginTwoStepSetup, useCurrentAdmin, useDisableTwoStep, useEnableTwoStep } from '../api/authQueries'
import { AuthLayout } from './AuthLayout'
import { FormSheet } from './FormSheet'

const backLink =
  'inline-flex min-h-11 items-center text-sm font-semibold underline decoration-rule hover:decoration-ink'

/** The key in groups of four, as authenticator apps show it and as it is easiest to type. */
const grouped = (key: string) => key.replace(/(.{4})/g, '$1 ').trim()

/**
 * Two-step sign-in for the signed-in admin (security review M7): set up an authenticator app, turn it on with a code
 * from it, keep the recovery codes; or turn it off with the password.
 */
export function TwoStepPage() {
  const { t } = useTranslation()
  const { data: admin } = useCurrentAdmin()
  const setup = useBeginTwoStepSetup()
  const enable = useEnableTwoStep()
  const disable = useDisableTwoStep()
  const [code, setCode] = useState('')
  const [password, setPassword] = useState('')
  const [fieldError, setFieldError] = useState<string | null>(null)

  const failure = setup.error ?? enable.error ?? disable.error
  const errorKey = failure ? errorMessageKey(failure) : null

  // Shown once, straight after turning it on: the codes are not kept anywhere the console can read again.
  if (enable.data) {
    return (
      <AuthLayout>
        <FormSheet
          title={t('auth.twoStep.savedTitle')}
          intro={t('auth.twoStep.savedIntro')}
          badge={<Stamp tone="cleared">{t('auth.twoStep.onStamp')}</Stamp>}
        >
          <div className="flex flex-col gap-5">
            <div>
              <h2 className="text-sm font-semibold">{t('auth.twoStep.recoveryCodes')}</h2>
              <ul className="mt-2 grid grid-cols-2 gap-x-6 gap-y-1.5 border border-rule bg-paper px-4 py-3 font-mono text-sm">
                {enable.data.recoveryCodes.map((recoveryCode) => (
                  <li key={recoveryCode}>{recoveryCode}</li>
                ))}
              </ul>
            </div>
            <p className="text-sm text-ink-muted">{t('auth.twoStep.otherSessions')}</p>
            <Link to="/" className={backLink}>
              {t('auth.twoStep.done')}
            </Link>
          </div>
        </FormSheet>
      </AuthLayout>
    )
  }

  const submitCode = (event: FormEvent) => {
    event.preventDefault()
    const entered = code.replace(/\s/g, '')
    if (!entered) {
      setFieldError('codeRequired')
      return
    }
    setFieldError(null)
    enable.mutate(entered, { onError: () => setCode('') })
  }

  const submitPassword = (event: FormEvent) => {
    event.preventDefault()
    if (!password) {
      setFieldError('passwordRequired')
      return
    }
    setFieldError(null)
    disable.mutate(password, {
      onSettled: () => setPassword(''),
      onSuccess: () => {
        setup.reset()
        enable.reset()
      },
    })
  }

  if (admin?.twoFactorEnabled) {
    return (
      <AuthLayout>
        <FormSheet
          title={t('auth.twoStep.title')}
          intro={t('auth.twoStep.onIntro')}
          badge={<Stamp tone="cleared">{t('auth.twoStep.onStamp')}</Stamp>}
        >
          <form noValidate onSubmit={submitPassword} className="flex flex-col gap-5">
            <input type="email" name="username" autoComplete="username" value={admin.email} readOnly hidden />
            {errorKey && <Alert>{t(`auth.errors.${errorKey}`)}</Alert>}
            <div>
              <h2 className="text-sm font-semibold">{t('auth.twoStep.offTitle')}</h2>
              <p className="mt-1 text-sm text-pretty text-ink-muted">{t('auth.twoStep.offHelp')}</p>
            </div>
            <PasswordField
              label={t('auth.twoStep.password')}
              autoComplete="current-password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              error={fieldError ? t(`auth.errors.${fieldError}`) : undefined}
            />
            <div className="mt-1 flex flex-col-reverse gap-3 sm:flex-row sm:items-center sm:justify-between">
              <Link to="/" className={backLink}>
                {t('auth.twoStep.back')}
              </Link>
              <Button type="submit" variant="quiet" disabled={disable.isPending}>
                {disable.isPending ? t('auth.twoStep.disabling') : t('auth.twoStep.disable')}
              </Button>
            </div>
          </form>
        </FormSheet>
      </AuthLayout>
    )
  }

  return (
    <AuthLayout>
      <FormSheet title={t('auth.twoStep.title')} intro={t('auth.twoStep.offIntro')}>
        {setup.data ? (
          <form noValidate onSubmit={submitCode} className="flex flex-col gap-5">
            {errorKey && <Alert>{t(`auth.errors.${errorKey}`)}</Alert>}
            <div>
              <h2 className="text-sm font-semibold">{t('auth.twoStep.keyTitle')}</h2>
              <p className="mt-1 text-sm text-pretty text-ink-muted">{t('auth.twoStep.keyHelp')}</p>
              <dl className="mt-3 border border-rule bg-paper px-4 py-3">
                <dt className="text-xs text-ink-muted">{t('auth.twoStep.key')}</dt>
                <dd className="mt-1 font-mono text-sm break-all select-all">{grouped(setup.data.key)}</dd>
              </dl>
              <a href={setup.data.uri} className={`${backLink} mt-1`}>
                {t('auth.twoStep.openApp')}
              </a>
            </div>
            <div>
              <h2 className="text-sm font-semibold">{t('auth.twoStep.codeTitle')}</h2>
              <TextField
                className="mt-2"
                label={t('auth.twoStep.code')}
                autoComplete="one-time-code"
                inputMode="numeric"
                spellCheck={false}
                value={code}
                onChange={(event) => setCode(event.target.value)}
                error={fieldError ? t(`auth.errors.${fieldError}`) : undefined}
              />
            </div>
            <div className="mt-1 flex flex-col-reverse gap-3 sm:flex-row sm:items-center sm:justify-between">
              <Link to="/" className={backLink}>
                {t('auth.changePassword.cancel')}
              </Link>
              <Button type="submit" disabled={enable.isPending}>
                {enable.isPending ? t('auth.twoStep.enabling') : t('auth.twoStep.enable')}
              </Button>
            </div>
          </form>
        ) : (
          <div className="flex flex-col gap-5">
            {errorKey && <Alert>{t(`auth.errors.${errorKey}`)}</Alert>}
            <div className="flex flex-col-reverse gap-3 sm:flex-row sm:items-center sm:justify-between">
              <Link to="/" className={backLink}>
                {t('auth.twoStep.back')}
              </Link>
              <Button onClick={() => setup.mutate()} disabled={setup.isPending}>
                {setup.isPending ? t('auth.twoStep.starting') : t('auth.twoStep.start')}
              </Button>
            </div>
          </div>
        )}
      </FormSheet>
    </AuthLayout>
  )
}
