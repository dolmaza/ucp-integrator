import { isApiError } from '@/shared/api/httpClient'

const known = [
  'Agent.AlreadyRegistered',
  'Agent.ApiKeyLabelInvalid',
  'Agent.ApiKeyNotFound',
  'Agent.ChangedConcurrently',
  'Agent.NameInvalid',
  'Agent.NotFound',
  'Agent.ProfileUrlInvalid',
  'Agent.RateLimitInvalid',
  'Agent.TooManyApiKeys',
] as const

/** The i18n key that explains a failed change, from the API's error code. */
export function agentErrorKey(error: unknown): string {
  if (isApiError(error, 0)) return 'agents.errors.network'
  if (isApiError(error, 403)) return 'agents.errors.forbidden'
  if (isApiError(error) && error.code && (known as readonly string[]).includes(error.code)) {
    return `agents.errors.${error.code.replace('.', '_')}`
  }
  return 'agents.errors.unexpected'
}
