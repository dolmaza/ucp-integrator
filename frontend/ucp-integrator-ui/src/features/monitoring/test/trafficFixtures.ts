import { http, HttpResponse } from 'msw'
import type { MonitoringSummary } from '../api/monitoringApi'
import { api } from './webhookFixtures'

const hour = Date.parse('2026-12-05T08:00:00Z')
const at = (minutes: number) => new Date(hour + minutes * 60_000).toISOString()

export function summary(overrides: Partial<MonitoringSummary> = {}): MonitoringSummary {
  return {
    window: '24h',
    from: at(-24 * 60),
    to: at(0),
    bucketSeconds: 1800,
    totals: { requests: 120, refused: 6, rejected: 4, failed: 2, p50Ms: 180, p95Ms: 840 },
    series: [
      { start: at(-90), requests: 40, rejected: 1, failed: 0, p95Ms: 700 },
      { start: at(-60), requests: 0, rejected: 0, failed: 0, p95Ms: null },
      { start: at(-30), requests: 80, rejected: 3, failed: 2, p95Ms: 1200 },
    ],
    byOperation: [
      { key: 'complete_checkout', requests: 20, refused: 5, rejected: 1, failed: 2, p95Ms: 1500 },
      { key: 'search_catalog', requests: 100, refused: 1, rejected: 3, failed: 0, p95Ms: 400 },
    ],
    byTransport: [
      { key: 'rest', requests: 90, refused: 4, rejected: 3, failed: 2, p95Ms: 900 },
      { key: 'mcp', requests: 30, refused: 2, rejected: 1, failed: 0, p95Ms: 500 },
    ],
    byAgent: [
      {
        profileUrl: 'https://shopper.example/.well-known/ucp',
        name: 'Shopper',
        requests: 100,
        rejected: 3,
        failed: 2,
        p95Ms: 850,
      },
      { profileUrl: 'https://cartwise.ai/ucp', name: null, requests: 20, rejected: 1, failed: 0, p95Ms: 300 },
    ],
    funnel: { created: 10, ready: 8, attempted: 6, escalated: 1, completed: 4, failed: 1, canceled: 2 },
    mandateRejections: [{ reason: 'mandate_amount_exceeded', count: 2 }],
    upstream: [
      { operation: 'checkout.complete', calls: 20, platformErrors: 1, failures: 5, averageMs: 420, maxMs: 2100 },
      { operation: 'catalog.search', calls: 100, platformErrors: 0, failures: 0, averageMs: 120, maxMs: 380 },
    ],
    upstreamSeries: [],
    ...overrides,
  }
}

export const withSummary = (body: MonitoringSummary = summary(), seen?: (window: string | null) => void) =>
  http.get(api('/admin/monitoring/summary'), ({ request }) => {
    seen?.(new URL(request.url).searchParams.get('window'))
    return HttpResponse.json(body)
  })
