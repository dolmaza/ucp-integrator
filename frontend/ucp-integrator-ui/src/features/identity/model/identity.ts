import { isApiError } from '@/shared/api/httpClient'
import type { IdentitySettings, IdentitySettingsInput } from '../api/identityApi'

export const otpFields = [
  'codeLength',
  'codeLifetimeSeconds',
  'maxCodeAttempts',
  'resendCooldownSeconds',
  'maxCodesPerPhonePerHour',
] as const
export const tokenFields = ['accessTokenLifetimeMinutes', 'refreshTokenLifetimeDays'] as const
/** Limits on what sign-in texts may cost, over all phones. */
export const limitFields = ['maxSmsPerHour'] as const

export type OtpField = (typeof otpFields)[number]
export type TokenField = (typeof tokenFields)[number]
export type LimitField = (typeof limitFields)[number]
export type NumberField = OtpField | TokenField | LimitField

/** The bounds the API enforces (IdentityLinkingSettings.Update). */
export const bounds: Record<NumberField, { min: number; max: number }> = {
  codeLength: { min: 4, max: 8 },
  codeLifetimeSeconds: { min: 60, max: 900 },
  maxCodeAttempts: { min: 3, max: 10 },
  resendCooldownSeconds: { min: 30, max: 600 },
  maxCodesPerPhonePerHour: { min: 1, max: 20 },
  accessTokenLifetimeMinutes: { min: 5, max: 1440 },
  refreshTokenLifetimeDays: { min: 1, max: 365 },
  maxSmsPerHour: { min: 10, max: 10000 },
}

export type SettingsDraft = {
  enabled: boolean
  smsSender: string
  emailSender: string
  /** Country calling codes as typed: "995, 49". */
  allowedCountryCodes: string
  notifySavedCardCharges: boolean
} & Record<NumberField, string>

export type SettingsProblem = NumberField | 'smsSender' | 'emailSender' | 'allowedCountryCodes'

export const toDraft = (settings: IdentitySettings): SettingsDraft => ({
  enabled: settings.enabled,
  smsSender: settings.smsSender ?? '',
  emailSender: settings.emailSender ?? '',
  allowedCountryCodes: settings.allowedCountryCodes.join(', '),
  maxSmsPerHour: String(settings.maxSmsPerHour),
  notifySavedCardCharges: settings.notifySavedCardCharges,
  ...(Object.fromEntries(otpFields.map((f) => [f, String(settings.otp[f])])) as Record<OtpField, string>),
  ...(Object.fromEntries(tokenFields.map((f) => [f, String(settings.tokens[f])])) as Record<TokenField, string>),
})

const whole = (text: string, { min, max }: { min: number; max: number }) => {
  const trimmed = text.trim()
  if (!/^\d+$/.test(trimmed)) return null
  const value = Number(trimmed)
  return value >= min && value <= max ? value : null
}

/** Up to 11 letters and digits, or up to 15 digits: what an SMS sender ID may be. */
export const isValidSender = (sender: string) =>
  /^[A-Za-z0-9]{1,11}$/.test(sender) ? /[A-Za-z]/.test(sender) || sender.length <= 15 : /^\d{1,15}$/.test(sender)

/** One plain address, as the API checks it (IdentityLinkingSettings.IsValidEmail). */
export const isValidEmailSender = (email: string) =>
  email.length <= 254 && /^[^\s@<>,;"]+@[^\s@<>,;"]+\.[^\s@<>,;".]+$/.test(email)

/** Calling codes from "995, +49": 1 to 20 codes of one to four digits, or null when the text is not that. */
export function parseCountryCodes(text: string): string[] | null {
  const codes = [
    ...new Set(
      text
        .split(/[\s,;]+/)
        .map((c) => c.replace(/^\+/, ''))
        .filter((c) => c !== ''),
    ),
  ]
  return codes.length >= 1 && codes.length <= 20 && codes.every((c) => /^[1-9]\d{0,3}$/.test(c)) ? codes : null
}

export function checkDraft(draft: SettingsDraft): Partial<Record<SettingsProblem, true>> {
  const problems: Partial<Record<SettingsProblem, true>> = {}
  if (parseCountryCodes(draft.allowedCountryCodes) === null) problems.allowedCountryCodes = true
  for (const field of [...otpFields, ...tokenFields, ...limitFields]) {
    if (whole(draft[field], bounds[field]) === null) problems[field] = true
  }
  const sender = draft.smsSender.trim()
  if ((draft.enabled && sender === '') || (sender !== '' && !isValidSender(sender))) problems.smsSender = true
  const email = draft.emailSender.trim()
  if ((draft.enabled && email === '') || (email !== '' && !isValidEmailSender(email))) problems.emailSender = true
  return problems
}

export const draftChanged = (draft: SettingsDraft, saved: IdentitySettings) =>
  JSON.stringify(draft) !== JSON.stringify(toDraft(saved))

export const toInput = (draft: SettingsDraft, revision: number): IdentitySettingsInput => ({
  revision,
  enabled: draft.enabled,
  smsSender: draft.smsSender.trim() || null,
  emailSender: draft.emailSender.trim() || null,
  maxSmsPerHour: Number(draft.maxSmsPerHour.trim()),
  allowedCountryCodes: parseCountryCodes(draft.allowedCountryCodes) ?? [],
  notifySavedCardCharges: draft.notifySavedCardCharges,
  otp: Object.fromEntries(otpFields.map((f) => [f, Number(draft[f].trim())])) as IdentitySettingsInput['otp'],
  tokens: Object.fromEntries(tokenFields.map((f) => [f, Number(draft[f].trim())])) as IdentitySettingsInput['tokens'],
})

/** One redirect URI a line; blank lines dropped. */
export const parseRedirectUris = (text: string) =>
  text
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter(Boolean)

/** Mirrors the API's ManageIdentityLinking policy. */
export const canManageIdentity = (roles: readonly string[]) => roles.includes('Admin')

const known = [
  'IdentityLinking.ChangedConcurrently',
  'IdentityLinking.SenderInvalid',
  'IdentityLinking.SenderRequired',
  'IdentityLinking.OtpPolicyInvalid',
  'IdentityLinking.TokenPolicyInvalid',
  'OAuthClient.NotFound',
  'OAuthClient.NameInvalid',
  'OAuthClient.RedirectUrisInvalid',
  'OAuthClient.NotConfidential',
  'OAuthClient.ChangedConcurrently',
  'IdentityLink.NotFound',
  'Agent.NotFound',
  'Linking.PhoneInvalid',
  'Sms.NotConfigured',
  'Sms.Rejected',
  'Sms.Unavailable',
] as const

export function identityErrorKey(error: unknown): string {
  if (isApiError(error, 0)) return 'identity.errors.network'
  if (isApiError(error, 403)) return 'identity.errors.forbidden'
  if (isApiError(error) && error.code && (known as readonly string[]).includes(error.code)) {
    return `identity.errors.${error.code.replace('.', '_')}`
  }
  if (isApiError(error, 400)) return 'identity.errors.invalid'
  return 'identity.errors.unexpected'
}

export const isStale = (error: unknown) => isApiError(error, 409)
