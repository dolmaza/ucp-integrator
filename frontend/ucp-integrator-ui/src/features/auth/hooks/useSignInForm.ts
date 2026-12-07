import { zodResolver } from '@hookform/resolvers/zod'
import { useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { errorMessageKey, needsSecondStep } from '../api/errorMessageKey'
import { useSignIn } from '../api/authQueries'
import { signInSchema, type SignInValues } from '../types/forms'

export function useSignInForm(redirect: string | undefined) {
  const navigate = useNavigate()
  const signIn = useSignIn()
  // Set once the gateway accepts the password and asks for the authenticator code.
  const [needsCode, setNeedsCode] = useState(false)
  const form = useForm<SignInValues>({
    resolver: zodResolver(signInSchema),
    defaultValues: { email: '', password: '', code: '' },
  })

  const onSubmit = form.handleSubmit(async ({ email, password, code }) => {
    if (needsCode && !code) {
      form.setError('code', { message: 'codeRequired' })
      form.setFocus('code')
      return
    }

    const session = await signIn
      .mutateAsync({ email, password, code: needsCode ? code : undefined })
      .catch((error: unknown) => {
        if (needsSecondStep(error)) {
          setNeedsCode(true)
          // The field mounts on the next render.
          setTimeout(() => form.setFocus('code'))
        } else if (needsCode && errorMessageKey(error) === 'invalidSecondFactor') {
          form.resetField('code')
          form.setFocus('code')
        } else {
          setNeedsCode(false)
          form.resetField('code')
          form.resetField('password')
          form.setFocus('password')
        }
        return null
      })
    if (!session) return
    if (session.profile.mustChangePassword) {
      await navigate({ to: '/change-password' })
    } else {
      await navigate({ href: redirect ?? '/' })
    }
  })

  return {
    form,
    onSubmit,
    needsCode,
    isSubmitting: signIn.isPending,
    errorKey: signIn.isError && !needsSecondStep(signIn.error) ? errorMessageKey(signIn.error) : null,
  }
}
