import { http, HttpResponse } from 'msw'
import { env } from '@/shared/config/env'
import type { AuditEntry, AuditEntrySummary } from '../api/auditApi'

export const api = (path: string) => new URL(path, env.VITE_API_URL).toString()

export function call(overrides: Partial<AuditEntrySummary> = {}): AuditEntrySummary {
  return {
    id: crypto.randomUUID(),
    occurredAt: '2026-12-05T09:00:00+00:00',
    requestId: 'req-7f3a',
    transport: 'rest',
    operation: 'complete_checkout',
    capability: 'dev.ucp.shopping.checkout',
    agentProfileUrl: 'https://shopper.example/.well-known/ucp',
    agentName: 'Shopper',
    buyerLinked: false,
    statusCode: 200,
    outcome: 'success',
    errorCode: null,
    resourceId: 'chk_123',
    resourceStatus: 'completed',
    durationMs: 412,
    ...overrides,
  }
}

export function entry(summary: AuditEntrySummary, overrides: Partial<AuditEntry> = {}): AuditEntry {
  return {
    entry: summary,
    requestMasked: '{"buyer":{"email":"j•••@example.com","phone":"+995•••••••56"}}',
    responseMasked: '{"id":"chk_123","status":"completed"}',
    truncated: false,
    revealable: true,
    reveals: [],
    ...overrides,
  }
}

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
