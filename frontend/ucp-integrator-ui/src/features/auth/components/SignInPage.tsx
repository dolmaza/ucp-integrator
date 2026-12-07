import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { PasswordField } from '@/components/PasswordField'
import { TextField } from '@/components/TextField'
import { useSignInForm } from '../hooks/useSignInForm'
import type { RedirectSearch } from '../types/forms'
import { AuthLayout } from './AuthLayout'
import { FormSheet } from './FormSheet'

export function SignInPage({ search }: { search: RedirectSearch }) {
  const { t } = useTranslation()
  const { form, onSubmit, needsCode, isSubmitting, errorKey } = useSignInForm(search.redirect)
  const { errors } = form.formState
  const notice = errorKey ?? (search.reason === 'expired' ? 'sessionExpired' : null)

  return (
    <AuthLayout>
      <FormSheet title={t('auth.signIn.title')} intro={t('auth.signIn.intro')}>
        <form noValidate onSubmit={onSubmit} className="flex flex-col gap-5">
          {notice && <Alert>{t(`auth.errors.${notice}`)}</Alert>}
          <TextField
            label={t('auth.signIn.email')}
            type="email"
            autoComplete="username"
            inputMode="email"
            spellCheck={false}
            error={errors.email?.message && t(`auth.errors.${errors.email.message}`)}
            {...form.register('email')}
          />
          <PasswordField
            label={t('auth.signIn.password')}
            autoComplete="current-password"
            error={errors.password?.message && t(`auth.errors.${errors.password.message}`)}
            {...form.register('password')}
          />
          {needsCode && (
            <>
              {!errorKey && <p className="text-sm text-pretty text-ink">{t('auth.signIn.codeNotice')}</p>}
              <TextField
                label={t('auth.signIn.code')}
                hint={t('auth.signIn.codeHint')}
                autoComplete="one-time-code"
                inputMode="text"
                spellCheck={false}
                error={errors.code?.message && t(`auth.errors.${errors.code.message}`)}
                {...form.register('code')}
              />
            </>
          )}
          <Button type="submit" disabled={isSubmitting} className="mt-1 w-full">
            {isSubmitting ? t('auth.signIn.submitting') : t('auth.signIn.submit')}
          </Button>
        </form>
      </FormSheet>
    </AuthLayout>
  )
}
