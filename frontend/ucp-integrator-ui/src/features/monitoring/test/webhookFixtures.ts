import { http, HttpResponse } from 'msw'
import { env } from '@/shared/config/env'
import type { Delivery, DeliveryPage } from '../api/webhooksApi'

export function delivery(overrides: Partial<Delivery> = {}): Delivery {
  return {
    id: crypto.randomUUID(),
    orderRef: '1042',
    orderRevision: 1,
    agentProfileUrl: 'https://shopper.example/.well-known/ucp',
    agentName: 'Shopper',
    url: 'https://hooks.shopper.example/ucp/orders',
    status: 'delivered',
    attempts: 1,
    occurredAt: '2026-12-05T09:00:00+00:00',
    nextAttemptAt: null,
    lastAttemptAt: '2026-12-05T09:00:01+00:00',
    lastStatusCode: 204,
    lastError: null,
    deliveredAt: '2026-12-05T09:00:01+00:00',
    createdAt: '2026-12-05T09:00:00+00:00',
    revision: 2,
    ...overrides,
  }
}

export const deadLetter = (overrides: Partial<Delivery> = {}) =>
  delivery({
    status: 'dead_lettered',
    attempts: 11,
    lastStatusCode: 500,
    lastError: 'The endpoint answered HTTP 500.',
    deliveredAt: null,
    ...overrides,
  })

export function page(
  items: Delivery[],
  counts: Record<string, number>,
  total = items.length,
  number = 1,
): DeliveryPage {
  return { items, total, page: number, pageSize: 25, counts }
}

export const api = (path: string) => new URL(path, env.VITE_API_URL).toString()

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
