import { zodResolver } from '@hookform/resolvers/zod'
import { useNavigate } from '@tanstack/react-router'
import { useForm } from 'react-hook-form'
import { errorMessageKey } from '../api/errorMessageKey'
import { useChangePassword } from '../api/authQueries'
import { changePasswordSchema, type ChangePasswordValues } from '../types/forms'

export function useChangePasswordForm() {
  const navigate = useNavigate()
  const change = useChangePassword()
  const form = useForm<ChangePasswordValues>({
    resolver: zodResolver(changePasswordSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
  })

  const onSubmit = form.handleSubmit(async ({ currentPassword, newPassword }) => {
    const session = await change.mutateAsync({ currentPassword, newPassword }).catch(() => null)
    if (session) await navigate({ to: '/' })
  })

  return {
    form,
    onSubmit,
    isSubmitting: change.isPending,
    errorKey: change.isError ? errorMessageKey(change.error) : null,
  }
}
