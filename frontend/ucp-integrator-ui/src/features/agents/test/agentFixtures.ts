import { http, HttpResponse } from 'msw'
import type { AgentDetails, AgentSummary } from '../api/agentsApi'
import { env } from '@/shared/config/env'

export const api = (path: string) => new URL(path, env.VITE_API_URL).toString()

export function agentSummary(overrides: Partial<AgentSummary> = {}): AgentSummary {
  return {
    id: crypto.randomUUID(),
    name: 'shopper.example',
    profileUrl: 'https://shopper.example/.well-known/ucp',
    status: 'allowed',
    registeredByAdmin: false,
    rateLimitPerMinute: null,
    activeApiKeys: 0,
    createdAt: '2026-12-04T09:00:00+00:00',
    statusChangedAt: '2026-12-04T09:00:00+00:00',
    lastSeenAt: '2026-12-05T08:30:00+00:00',
    lastAuthMethod: 'signature',
    revision: 1,
    ...overrides,
  }
}

export const details = (agent: AgentSummary, apiKeys: AgentDetails['apiKeys'] = []): AgentDetails => ({
  agent,
  apiKeys,
})

export const signedInAs = (roles: string[]) =>
  http.get(api('/admin/auth/me'), () =>
    HttpResponse.json({
      id: crypto.randomUUID(),
      email: 'admin@local.dev',
      roles,
      mustChangePassword: false,
      twoFactorEnabled: false,
    }),
  )
