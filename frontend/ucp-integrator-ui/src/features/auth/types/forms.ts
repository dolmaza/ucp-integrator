import { z } from 'zod'

export const minimumPasswordLength = 12

/** Messages are i18n keys under auth.errors, translated where they are shown. */
export const signInSchema = z.object({
  email: z.string().trim().min(1, 'emailRequired').pipe(z.email('emailInvalid')),
  password: z.string().min(1, 'passwordRequired'),
  /** Asked for only when the account has two-step sign-in; spaces are how people copy codes. */
  code: z.string().trim().max(32).optional(),
})

export type SignInValues = z.infer<typeof signInSchema>

export const changePasswordSchema = z
  .object({
    currentPassword: z.string().min(1, 'currentRequired'),
    newPassword: z.string().min(minimumPasswordLength, 'tooShort'),
    confirmPassword: z.string(),
  })
  .refine((v) => v.newPassword === v.confirmPassword, { path: ['confirmPassword'], message: 'mismatch' })
  .refine((v) => v.newPassword !== v.currentPassword, { path: ['newPassword'], message: 'sameAsCurrent' })

export type ChangePasswordValues = z.infer<typeof changePasswordSchema>

/** Only same-origin paths survive as a post-sign-in destination (no open redirect). */
export const redirectSearchSchema = z.object({
  redirect: z
    .string()
    .refine((path) => path.startsWith('/') && !path.startsWith('//') && !path.startsWith('/\\'))
    .optional()
    .catch(undefined),
  reason: z.literal('expired').optional().catch(undefined),
})

export type RedirectSearch = z.infer<typeof redirectSearchSchema>
