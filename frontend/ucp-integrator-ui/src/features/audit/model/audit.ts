import type { StampTone } from '@/components/Stamp'
import { isApiError } from '@/shared/api/httpClient'
import type { Outcome } from '../api/auditApi'

/** Success cleared; a business refusal pending (the agent can act on it); a bad request void; a gateway failure refused. */
export const outcomeTone = {
  success: 'cleared',
  refused: 'pending',
  rejected: 'void',
  failed: 'refused',
} satisfies Record<Outcome, StampTone>

export const toneOf = (outcome: string): StampTone => outcomeTone[outcome as Outcome] ?? 'void'

/** Mirrors the API's RevealPersonalData policy: only an admin may lift the masking. */
export const canReveal = (roles: readonly string[]) => roles.includes('Admin')

export function hostOf(url: string) {
  try {
    return new URL(url).host
  } catch {
    return url
  }
}

/** Indented JSON for reading; anything that is not JSON is shown as it came. */
export function pretty(payload: string | null) {
  if (payload === null || payload === '') return null
  try {
    return JSON.stringify(JSON.parse(payload), null, 2)
  } catch {
    return payload
  }
}

const known = ['Audit.NotFound', 'Audit.NotRevealable', 'Audit.InvalidCursor'] as const

export function auditErrorKey(error: unknown): string {
  if (isApiError(error, 0)) return 'audit.errors.network'
  if (isApiError(error, 403)) return 'audit.errors.forbidden'
  if (isApiError(error, 404)) return 'audit.errors.Audit_NotFound'
  if (isApiError(error) && error.code && (known as readonly string[]).includes(error.code)) {
    return `audit.errors.${error.code.replace('.', '_')}`
  }
  return 'audit.errors.unexpected'
}
