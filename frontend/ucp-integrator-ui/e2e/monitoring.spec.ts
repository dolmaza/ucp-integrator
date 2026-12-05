import { expect, test, type Page } from '@playwright/test'
import { mockGateway, signIn } from './fixtures.js'
import { summary } from './trafficData.js'

const minutesAgo = (minutes: number) => new Date(Date.now() - minutes * 60_000).toISOString()

const delivery = (overrides: Record<string, unknown>) => ({
  id: crypto.randomUUID(),
  orderRef: '1042',
  orderRevision: 1,
  agentProfileUrl: 'https://agents.gemini.example/ucp/profile.json',
  agentName: 'Gemini Shopping',
  url: 'https://agents.gemini.example/ucp/webhooks/orders',
  status: 'delivered',
  attempts: 1,
  occurredAt: minutesAgo(12),
  nextAttemptAt: null,
  lastAttemptAt: minutesAgo(12),
  lastStatusCode: 204,
  lastError: null,
  deliveredAt: minutesAgo(12),
  createdAt: minutesAgo(12),
  revision: 2,
  ...overrides,
})

const unreachable = delivery({
  orderRef: '1027',
  orderRevision: 1,
  agentName: null,
  agentProfileUrl: 'https://old-agent.example/ucp',
  url: 'https://old-agent.example/ucp/orders',
  status: 'dead_lettered',
  attempts: 11,
  lastStatusCode: null,
  lastError: 'The endpoint could not be reached: Connection refused (old-agent.example:443)',
  deliveredAt: null,
  occurredAt: minutesAgo(2900),
})

const deadLetters = [
  delivery({
    orderRef: '1039',
    orderRevision: 2,
    agentName: 'cartwise.ai',
    agentProfileUrl: 'https://cartwise.ai/.well-known/ucp',
    url: 'https://hooks.cartwise.ai/ucp/orders',
    status: 'dead_lettered',
    attempts: 11,
    lastStatusCode: 503,
    lastError: 'The endpoint answered HTTP 503.',
    deliveredAt: null,
    occurredAt: minutesAgo(1500),
  }),
  unreachable,
]

const ledger = [
  delivery({
    orderRef: '1044',
    status: 'pending',
    attempts: 2,
    lastStatusCode: 500,
    deliveredAt: null,
    nextAttemptAt: minutesAgo(-1),
    occurredAt: minutesAgo(1),
  }),
  delivery({ orderRef: '1043', orderRevision: 1, occurredAt: minutesAgo(4) }),
  delivery({ orderRef: '1042', orderRevision: 3, occurredAt: minutesAgo(9) }),
  delivery({
    orderRef: '1042',
    orderRevision: 2,
    occurredAt: minutesAgo(40),
    agentName: 'Supra partner POS',
    url: 'https://pos.supra.ge/hooks/ucp',
  }),
  ...deadLetters,
  delivery({ orderRef: '1038', orderRevision: 1, attempts: 3, occurredAt: minutesAgo(3000) }),
]

const counts = { pending: 1, delivered: 138, dead_lettered: 2 }

async function mockDeliveries(page: Page) {
  await page.route('**/admin/webhooks/deliveries?*', (route) => {
    const status = new URL(route.request().url()).searchParams.get('status')
    const items = status ? ledger.filter((d) => d.status === status) : ledger
    const total = status ? (counts[status as keyof typeof counts] ?? 0) : 141
    return route.fulfill({ json: { items, total, page: 1, pageSize: 25, counts } })
  })
  await page.route('**/admin/monitoring/summary?*', (route) => route.fulfill({ json: summary }))
  await page.route(/\/admin\/webhooks\/deliveries\/[0-9a-f-]+$/, (route) => {
    const id = route.request().url().split('/').pop()
    return route.fulfill({ json: ledger.find((d) => d.id === id) })
  })
}

test('monitoring puts the dead letters before the ledger', async ({ page }, info) => {
  await mockGateway(page)
  await mockDeliveries(page)
  await page.goto('/monitoring')
  await signIn(page)

  await expect(page.getByRole('heading', { name: 'Monitoring', level: 1 })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Replay the event for order 1039' })).toBeVisible()
  await expect(page.getByRole('button', { name: 'All 141' })).toHaveAttribute('aria-pressed', 'true')
  await page.screenshot({ path: info.outputPath('monitoring.png'), fullPage: true })
})

test("a dead letter's record shows its last attempt", async ({ page }, info) => {
  await mockGateway(page)
  await mockDeliveries(page)
  await page.goto(`/monitoring/webhooks/${unreachable.id}`)
  await signIn(page)

  await expect(page.getByRole('heading', { name: 'Order 1027 · created', level: 1 })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Replay' })).toBeVisible()
  await page.screenshot({ path: info.outputPath('delivery.png'), fullPage: true })
})
