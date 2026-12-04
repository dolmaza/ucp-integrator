import { zodResolver } from '@hookform/resolvers/zod'
import { useNavigate } from '@tanstack/react-router'
import { useForm } from 'react-hook-form'
import { errorMessageKey } from '../api/errorMessageKey'
import { useSignIn } from '../api/authQueries'
import { signInSchema, type SignInValues } from '../types/forms'

export function useSignInForm(redirect: string | undefined) {
  const navigate = useNavigate()
  const signIn = useSignIn()
  const form = useForm<SignInValues>({
    resolver: zodResolver(signInSchema),
    defaultValues: { email: '', password: '' },
  })

  const onSubmit = form.handleSubmit(async (values) => {
    const session = await signIn.mutateAsync(values).catch(() => null)
    if (!session) {
      form.resetField('password')
      form.setFocus('password')
      return
    }
    if (session.profile.mustChangePassword) {
      await navigate({ to: '/change-password' })
    } else {
      await navigate({ href: redirect ?? '/' })
    }
  })

  return {
    form,
    onSubmit,
    isSubmitting: signIn.isPending,
    errorKey: signIn.isError ? errorMessageKey(signIn.error) : null,
  }
}
