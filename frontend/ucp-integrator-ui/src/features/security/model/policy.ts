import { isApiError } from '@/shared/api/httpClient'
import type { NewAgentStatus, SecurityPolicy, SecurityPolicyInput } from '../api/securityApi'

export const newAgentStatuses: readonly NewAgentStatus[] = ['pendingApproval', 'allowed', 'denied']
export const limits = { rateLimit: { min: 1, max: 100_000 }, retentionDays: { min: 1, max: 3650 } } as const

export type PolicyDraft = {
  requireSignedRequests: boolean
  newAgentStatus: NewAgentStatus
  defaultRateLimitPerMinute: string
  dataRetentionDays: string
}

export type PolicyProblem = 'rateLimit' | 'retentionDays'

export const toDraft = (policy: SecurityPolicy): PolicyDraft => ({
  requireSignedRequests: policy.requireSignedRequests,
  newAgentStatus: policy.newAgentStatus,
  defaultRateLimitPerMinute: String(policy.defaultRateLimitPerMinute),
  dataRetentionDays: String(policy.dataRetentionDays),
})

const whole = (text: string, { min, max }: { min: number; max: number }) => {
  const trimmed = text.trim()
  if (!/^\d+$/.test(trimmed)) return null
  const value = Number(trimmed)
  return value >= min && value <= max ? value : null
}

export function checkDraft(draft: PolicyDraft): Partial<Record<PolicyProblem, true>> {
  return {
    ...(whole(draft.defaultRateLimitPerMinute, limits.rateLimit) === null && { rateLimit: true }),
    ...(whole(draft.dataRetentionDays, limits.retentionDays) === null && { retentionDays: true }),
  }
}

export const draftChanged = (draft: PolicyDraft, saved: SecurityPolicy) =>
  JSON.stringify(draft) !== JSON.stringify(toDraft(saved))

export const toInput = (draft: PolicyDraft, revision: number): SecurityPolicyInput => ({
  revision,
  requireSignedRequests: draft.requireSignedRequests,
  newAgentStatus: draft.newAgentStatus,
  defaultRateLimitPerMinute: Number(draft.defaultRateLimitPerMinute.trim()),
  dataRetentionDays: Number(draft.dataRetentionDays.trim()),
})

/** Mirrors the API's ManageSecurity policy: only admins change what protects the gateway. */
export const canManageSecurity = (roles: readonly string[]) => roles.includes('Admin')

const known = [
  'SecurityPolicy.NewAgentStatusInvalid',
  'SecurityPolicy.RateLimitInvalid',
  'SecurityPolicy.RetentionInvalid',
  'SecurityPolicy.StaleRevision',
  'SigningKey.ActiveCannotBeRevoked',
  'SigningKey.ChangedConcurrently',
  'SigningKey.NotActive',
  'SigningKey.NotFound',
] as const

export function securityErrorKey(error: unknown): string {
  if (isApiError(error, 0)) return 'security.errors.network'
  if (isApiError(error, 403)) return 'security.errors.forbidden'
  if (isApiError(error) && error.code && (known as readonly string[]).includes(error.code)) {
    return `security.errors.${error.code.replace('.', '_')}`
  }
  return 'security.errors.unexpected'
}

/** Someone else saved first: the only recovery is to load their version. */
export const isStale = (error: unknown) => isApiError(error, 409)
