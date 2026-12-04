import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { PasswordField } from '@/components/PasswordField'
import { Stamp } from '@/components/Stamp'
import { useCurrentAdmin } from '../api/authQueries'
import { useChangePasswordForm } from '../hooks/useChangePasswordForm'
import { useSignOutAndLeave } from '../hooks/useSignOutAndLeave'
import { AuthLayout } from './AuthLayout'
import { FormSheet } from './FormSheet'

export function ChangePasswordPage() {
  const { t } = useTranslation()
  const { data: admin } = useCurrentAdmin()
  const { form, onSubmit, isSubmitting, errorKey } = useChangePasswordForm()
  const { signOut, isSigningOut } = useSignOutAndLeave()
  const { errors } = form.formState
  const forced = admin?.mustChangePassword ?? false
  const message = (key: string | undefined) => key && t(`auth.errors.${key}`)

  return (
    <AuthLayout>
      <FormSheet
        title={forced ? t('auth.changePassword.forcedTitle') : t('auth.changePassword.title')}
        intro={forced ? t('auth.changePassword.forcedIntro') : t('auth.changePassword.intro')}
        badge={forced ? <Stamp tone="pending">{t('auth.changePassword.forcedStamp')}</Stamp> : undefined}
      >
        <form noValidate onSubmit={onSubmit} className="flex flex-col gap-5">
          {admin && <input type="email" name="username" autoComplete="username" value={admin.email} readOnly hidden />}
          {errorKey && <Alert>{t(`auth.errors.${errorKey}`)}</Alert>}
          <PasswordField
            label={t('auth.changePassword.current')}
            autoComplete="current-password"
            error={message(errors.currentPassword?.message)}
            {...form.register('currentPassword')}
          />
          <PasswordField
            label={t('auth.changePassword.new')}
            hint={t('auth.changePassword.newHint')}
            autoComplete="new-password"
            error={message(errors.newPassword?.message)}
            {...form.register('newPassword')}
          />
          <PasswordField
            label={t('auth.changePassword.confirm')}
            autoComplete="new-password"
            error={message(errors.confirmPassword?.message)}
            {...form.register('confirmPassword')}
          />
          <div className="mt-1 flex flex-col-reverse gap-3 sm:flex-row sm:items-center sm:justify-between">
            {forced ? (
              <Button variant="quiet" onClick={signOut} disabled={isSigningOut} className="px-0!">
                {t('auth.changePassword.signOutInstead')}
              </Button>
            ) : (
              <Link
                to="/"
                className="inline-flex min-h-11 items-center text-sm font-semibold underline decoration-rule hover:decoration-ink"
              >
                {t('auth.changePassword.cancel')}
              </Link>
            )}
            <Button type="submit" disabled={isSubmitting}>
              {isSubmitting ? t('auth.changePassword.submitting') : t('auth.changePassword.submit')}
            </Button>
          </div>
        </form>
      </FormSheet>
    </AuthLayout>
  )
}
