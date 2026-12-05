/** A believable day of agent traffic for the monitoring and audit screens, shaped like the API's answers. */

const now = Date.now()
const bucket = 30 * 60_000
const start = Math.floor(now / bucket) * bucket - 47 * bucket

// A quiet night, a working-day swell and one bad half hour around the platform's slow spell.
const shape = (i: number) => Math.round(18 + 70 * Math.max(0, Math.sin(((i - 10) / 47) * Math.PI)) + (i % 5) * 3)

const series = Array.from({ length: 48 }, (_, i) => {
  const requests = i < 4 ? 0 : shape(i)
  const failed = i === 38 ? 9 : i === 39 ? 4 : i % 11 === 0 ? 1 : 0
  const rejected = Math.round(requests * 0.03)
  return {
    start: new Date(start + i * bucket).toISOString(),
    requests,
    rejected,
    failed: requests ? failed : 0,
    p95Ms: requests ? (i === 38 ? 2400 : i === 39 ? 1700 : 520 + (i % 7) * 60) : null,
  }
})

const sum = (key: 'requests' | 'rejected' | 'failed') => series.reduce((total, b) => total + b[key], 0)

export const summary = {
  window: '24h',
  from: new Date(start).toISOString(),
  to: new Date(now).toISOString(),
  bucketSeconds: 1800,
  totals: {
    requests: sum('requests'),
    refused: 41,
    rejected: sum('rejected'),
    failed: sum('failed'),
    p50Ms: 212,
    p95Ms: 880,
  },
  series,
  byOperation: [
    { key: 'search_catalog', requests: 1210, refused: 0, rejected: 31, failed: 3, p95Ms: 610 },
    { key: 'get_product', requests: 640, refused: 0, rejected: 9, failed: 1, p95Ms: 340 },
    { key: 'create_checkout', requests: 182, refused: 4, rejected: 5, failed: 2, p95Ms: 980 },
    { key: 'update_checkout', requests: 260, refused: 6, rejected: 4, failed: 1, p95Ms: 860 },
    { key: 'complete_checkout', requests: 121, refused: 31, rejected: 2, failed: 11, p95Ms: 2140 },
    { key: 'get_order', requests: 74, refused: 0, rejected: 1, failed: 0, p95Ms: 180 },
  ],
  byTransport: [
    { key: 'rest', requests: 1830, refused: 30, rejected: 40, failed: 13, p95Ms: 900 },
    { key: 'mcp', requests: 677, refused: 11, rejected: 12, failed: 5, p95Ms: 820 },
  ],
  byAgent: [
    {
      profileUrl: 'https://agents.gemini.example/ucp/profile.json',
      name: 'Gemini Shopping',
      requests: 1620,
      rejected: 30,
      failed: 12,
      p95Ms: 870,
    },
    {
      profileUrl: 'https://cartwise.ai/.well-known/ucp',
      name: 'cartwise.ai',
      requests: 702,
      rejected: 18,
      failed: 5,
      p95Ms: 940,
    },
    { profileUrl: 'https://old-agent.example/ucp', name: null, requests: 185, rejected: 4, failed: 1, p95Ms: 610 },
  ],
  funnel: { created: 182, ready: 141, attempted: 121, escalated: 9, completed: 88, failed: 24, canceled: 17 },
  mandateRejections: [
    { reason: 'mandate_amount_exceeded', count: 11 },
    { reason: 'mandate_expired', count: 6 },
    { reason: 'mandate_signature_invalid', count: 2 },
  ],
  upstream: [
    { operation: 'catalog.search', calls: 1210, platformErrors: 0, failures: 4, averageMs: 240, maxMs: 1900 },
    { operation: 'catalog.product', calls: 640, platformErrors: 12, failures: 1, averageMs: 120, maxMs: 810 },
    { operation: 'checkout.create', calls: 182, platformErrors: 3, failures: 2, averageMs: 410, maxMs: 2600 },
    { operation: 'checkout.complete', calls: 121, platformErrors: 5, failures: 17, averageMs: 980, maxMs: 10000 },
  ],
  upstreamSeries: [],
}

const minutesAgo = (minutes: number) => new Date(now - minutes * 60_000).toISOString()

const call = (overrides: Record<string, unknown>) => ({
  id: crypto.randomUUID(),
  occurredAt: minutesAgo(3),
  requestId: `req-${Math.random().toString(16).slice(2, 10)}`,
  transport: 'rest',
  operation: 'search_catalog',
  capability: 'dev.ucp.shopping.catalog.search',
  agentProfileUrl: 'https://agents.gemini.example/ucp/profile.json',
  agentName: 'Gemini Shopping',
  buyerLinked: false,
  statusCode: 200,
  outcome: 'success',
  errorCode: null,
  resourceId: null,
  resourceStatus: null,
  durationMs: 214,
  ...overrides,
})

export const refusedCall = call({
  occurredAt: minutesAgo(2),
  requestId: 'req-7f3a90c1',
  operation: 'complete_checkout',
  capability: 'dev.ucp.shopping.checkout',
  buyerLinked: true,
  outcome: 'refused',
  errorCode: 'mandate_amount_exceeded',
  resourceId: 'chk_01JD8Z4QK7',
  resourceStatus: 'ready_for_complete',
  durationMs: 1840,
})

export const calls = [
  refusedCall,
  call({
    occurredAt: minutesAgo(2.5),
    transport: 'mcp',
    agentName: 'cartwise.ai',
    agentProfileUrl: 'https://cartwise.ai/.well-known/ucp',
  }),
  call({
    occurredAt: minutesAgo(4),
    operation: 'update_checkout',
    capability: 'dev.ucp.shopping.checkout',
    resourceId: 'chk_01JD8Z4QK7',
    resourceStatus: 'ready_for_complete',
    durationMs: 640,
  }),
  call({
    occurredAt: minutesAgo(6),
    operation: 'get_order',
    capability: 'dev.ucp.shopping.order',
    statusCode: 404,
    outcome: 'rejected',
    errorCode: 'not_found',
    resourceId: 'ord_unknown',
    agentName: null,
    agentProfileUrl: 'https://old-agent.example/ucp',
    durationMs: 38,
  }),
  call({
    occurredAt: minutesAgo(9),
    operation: 'complete_checkout',
    capability: 'dev.ucp.shopping.checkout',
    statusCode: 502,
    outcome: 'failed',
    errorCode: 'upstream_unavailable',
    resourceId: 'chk_01JD8Y2N3A',
    durationMs: 10012,
  }),
  call({ occurredAt: minutesAgo(11), operation: 'get_product', resourceId: 'prod_tea_earl', durationMs: 96 }),
]

export const refusedEntry = {
  entry: refusedCall,
  requestMasked: JSON.stringify({
    checkout: { id: 'chk_01JD8Z4QK7' },
    buyer: { first_name: 'N•••', last_name: 'B•••', email: 'n•••@example.ge', phone_number: '+995•••••••56' },
    payment: { credential: '[redacted]', mandate: { amount: 18450, currency: 'GEL' } },
  }),
  responseMasked: JSON.stringify({
    id: 'chk_01JD8Z4QK7',
    status: 'ready_for_complete',
    messages: [
      {
        type: 'error',
        code: 'mandate_amount_exceeded',
        content: 'The mandate allows up to 150.00 GEL; the checkout totals 184.50 GEL.',
        severity: 'recoverable',
      },
    ],
  }),
  truncated: false,
  revealable: true,
  reveals: [{ adminEmail: 'ops-lead@local.dev', revealedAt: minutesAgo(1) }],
}

export const revealedPayload = {
  id: refusedCall.id,
  request: JSON.stringify({
    checkout: { id: 'chk_01JD8Z4QK7' },
    buyer: { first_name: 'Nino', last_name: 'Beridze', email: 'nino@example.ge', phone_number: '+995555123456' },
    payment: { credential: '[redacted]', mandate: { amount: 18450, currency: 'GEL' } },
  }),
  response: refusedEntry.responseMasked,
  revealedAt: new Date(now).toISOString(),
}
