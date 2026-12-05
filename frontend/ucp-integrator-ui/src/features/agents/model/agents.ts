import type { StampTone } from '@/components/Stamp'
import type { AgentStatus, AgentSummary } from '../api/agentsApi'

export const statusTone = {
  allowed: 'cleared',
  pendingApproval: 'pending',
  denied: 'refused',
} satisfies Record<AgentStatus, StampTone>

/** The host an agent's profile lives on: what an operator recognises it by. */
export function profileHost(profileUrl: string) {
  try {
    return new URL(profileUrl).host
  } catch {
    return profileUrl
  }
}

/** Waiting agents, longest-waiting first: the queue is cleared in arrival order. */
export const waiting = (agents: readonly AgentSummary[]) =>
  agents.filter((a) => a.status === 'pendingApproval').sort((a, b) => a.createdAt.localeCompare(b.createdAt))

/** Mirrors the API's ManageIntegration policy: viewers read the registry only. */
export const canManageAgents = (roles: readonly string[]) => roles.includes('Admin') || roles.includes('Integrator')

export const maxRateLimit = 100_000
export const maxActiveKeys = 5

/** A blank field follows the policy default; anything else must be a whole number in range. */
export function parseRateLimit(text: string): { ok: true; value: number | null } | { ok: false } {
  const trimmed = text.trim()
  if (trimmed === '') return { ok: true, value: null }
  if (!/^\d+$/.test(trimmed)) return { ok: false }
  const value = Number(trimmed)
  return value >= 1 && value <= maxRateLimit ? { ok: true, value } : { ok: false }
}

/** A profile URL the API will accept: absolute http(s), no credentials, no fragment. */
export function isProfileUrl(text: string) {
  try {
    const url = new URL(text.trim())
    return (url.protocol === 'https:' || url.protocol === 'http:') && !url.username && !url.password && !url.hash
  } catch {
    return false
  }
}
