import { isApiError } from '@/shared/api/httpClient'

const byCode: Record<string, string> = {
  'Auth.InvalidCredentials': 'invalidCredentials',
  'Auth.IncorrectCurrentPassword': 'incorrectCurrentPassword',
  'Auth.WeakPassword': 'weakPassword',
  'Auth.NotAuthenticated': 'sessionExpired',
}

/** Maps a failed auth call to an auth.errors.* key; the server's English title is never shown as-is. */
export function errorMessageKey(error: unknown): string {
  if (!isApiError(error)) return 'unexpected'
  const mapped = error.code ? byCode[error.code] : undefined
  if (mapped) return mapped
  if (error.status === 0) return 'unreachable'
  if (error.status === 429) return 'tooManyAttempts'
  if (error.status === 401) return 'sessionExpired'
  return 'unexpected'
}
