import { expect, test, type Page } from '@playwright/test'
import { mockGateway, signIn } from './fixtures.js'

const daysFromNow = (days: number) => new Date(Date.now() + days * 86_400_000).toISOString()

const agent = (overrides: Record<string, unknown>) => ({
  id: crypto.randomUUID(),
  name: 'shopper.example',
  profileUrl: 'https://shopper.example/.well-known/ucp',
  status: 'allowed',
  registeredByAdmin: false,
  rateLimitPerMinute: null,
  activeApiKeys: 0,
  createdAt: '2026-12-04T09:12:00+00:00',
  statusChangedAt: '2026-12-04T09:12:00+00:00',
  lastSeenAt: '2026-12-05T08:31:00+00:00',
  lastAuthMethod: 'signature',
  revision: 1,
  ...overrides,
})

const partner = agent({
  name: 'Supra partner POS',
  registeredByAdmin: true,
  rateLimitPerMinute: 600,
  activeApiKeys: 2,
  lastAuthMethod: 'apiKey',
})

const agents = [
  agent({
    name: 'Gemini Shopping',
    profileUrl: 'https://agents.gemini.example/ucp/profile.json',
    status: 'pendingApproval',
  }),
  agent({
    name: 'cartwise.ai',
    profileUrl: 'https://cartwise.ai/.well-known/ucp',
    status: 'pendingApproval',
    lastAuthMethod: 'none',
  }),
  agent({
    name: 'Supra partner POS',
    registeredByAdmin: true,
    rateLimitPerMinute: 600,
    activeApiKeys: 2,
    lastAuthMethod: 'apiKey',
  }),
  agent({ name: 'shopper.example' }),
  agent({
    name: 'scraper.example',
    profileUrl: 'https://scraper.example/ucp',
    status: 'denied',
    lastSeenAt: null,
    lastAuthMethod: null,
  }),
]

const keys = [
  {
    id: crypto.randomUUID(),
    prefix: 'k3x9q2m4p7w1',
    label: 'Store POS, Vake',
    createdAt: '2026-12-01T10:00:00+00:00',
    revokedAt: null,
  },
  {
    id: crypto.randomUUID(),
    prefix: 'b8n2c5v1z0r6',
    label: 'Staging',
    createdAt: '2026-11-20T10:00:00+00:00',
    revokedAt: null,
  },
  {
    id: crypto.randomUUID(),
    prefix: 'h4j6l8s0d2f5',
    label: '',
    createdAt: '2026-11-02T10:00:00+00:00',
    revokedAt: '2026-11-19T16:20:00+00:00',
  },
]

async function mockAgents(page: Page) {
  await page.route(/\/admin\/agents$/, (route) => route.fulfill({ json: agents }))
  await page.route(new RegExp(`/admin/agents/${partner.id}$`), (route) =>
    route.fulfill({ json: { agent: partner, apiKeys: keys } }),
  )
  await page.route(new RegExp(`/admin/agents/${partner.id}/api-keys$`), (route) =>
    route.fulfill({
      status: 201,
      json: {
        key: {
          id: crypto.randomUUID(),
          prefix: 'p0s7v2q8w3e1',
          label: 'Tablet till',
          createdAt: new Date().toISOString(),
          revokedAt: null,
        },
        secret: 'ucpk_p0s7v2q8w3e1_7Kq2xN9vRbT4mW8sLc1dF6hJ3pZ0aY5uE2gQ9iO4nB8',
      },
    }),
  )
}

async function mockSecurity(page: Page) {
  await page.route(/\/admin\/security-policy$/, (route) =>
    route.fulfill({
      json: {
        requireSignedRequests: true,
        newAgentStatus: 'pendingApproval',
        defaultRateLimitPerMinute: 120,
        dataRetentionDays: 90,
        revision: 3,
        updatedAt: '2026-12-03T14:05:00+00:00',
      },
    }),
  )
  await page.route(/\/admin\/signing-keys$/, (route) =>
    route.fulfill({
      json: [
        {
          keyId: 'Vb3nZ8qL0xT2pR6mW4sY1cK9dF7hJ5gA3eQ0uI8oN2',
          algorithm: 'ES256',
          curve: 'P-256',
          x: 'x',
          y: 'y',
          status: 'active',
          createdAt: '2026-12-03T14:10:00+00:00',
          retiredAt: null,
          publishedUntil: null,
          revokedAt: null,
        },
        {
          keyId: 'Mt7cX1vB9nQ3wE5rT8yU2iO6pA4sD0fG7hJ1kL9zX3',
          algorithm: 'ES256',
          curve: 'P-256',
          x: 'x',
          y: 'y',
          status: 'retired',
          createdAt: '2026-09-01T09:00:00+00:00',
          retiredAt: daysFromNow(-2),
          publishedUntil: daysFromNow(5),
          revokedAt: null,
        },
        {
          keyId: 'Qa2sW4eD6rF8tG0yH1uJ3iK5oL7pZ9xC2vB4nM6qE8',
          algorithm: 'ES256',
          curve: 'P-256',
          x: 'x',
          y: 'y',
          status: 'revoked',
          createdAt: '2026-06-01T09:00:00+00:00',
          retiredAt: '2026-09-01T09:00:00+00:00',
          publishedUntil: '2026-09-08T09:00:00+00:00',
          revokedAt: '2026-09-02T11:00:00+00:00',
        },
      ],
    }),
  )
}

test('the agents page puts the queue first', async ({ page }, info) => {
  await mockGateway(page)
  await mockAgents(page)
  await page.goto('/agents')
  await signIn(page)

  await expect(page.getByRole('heading', { name: 'Agents', level: 1 })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Approve Gemini Shopping' })).toBeVisible()
  await page.screenshot({ path: info.outputPath('agents.png'), fullPage: true })

  await page.getByRole('button', { name: 'Register agent' }).click()
  await expect(page.getByLabel('Profile URL')).toBeFocused()
  await page.screenshot({ path: info.outputPath('agents-register.png'), fullPage: true })
})

test("an agent's record issues a key once", async ({ page }, info) => {
  await mockGateway(page)
  await mockAgents(page)
  await page.goto(`/agents/${partner.id}`)
  await signIn(page)

  await expect(page.getByRole('heading', { name: 'Supra partner POS', level: 1 })).toBeVisible()
  await expect(page.getByRole('link', { name: 'All agents' })).not.toHaveAttribute('aria-current')
  await page.screenshot({ path: info.outputPath('agent.png'), fullPage: true })

  await page.getByLabel('Label').fill('Tablet till')
  await page.getByRole('button', { name: 'Issue key' }).click()
  await expect(page.getByLabel('API key secret')).toContainText('ucpk_p0s7v2q8w3e1_')
  await page.screenshot({ path: info.outputPath('agent-key.png'), fullPage: true })
})

test('the security page lists the rules and the seals', async ({ page }, info) => {
  await mockGateway(page)
  await mockSecurity(page)
  await page.goto('/security')
  await signIn(page)

  await expect(page.getByRole('heading', { name: 'Security', level: 1 })).toBeVisible()
  await expect(page.getByText('Retiring')).toBeVisible()
  await page.screenshot({ path: info.outputPath('security.png'), fullPage: true })

  await page.getByRole('button', { name: 'Rotate key' }).click()
  await expect(page.getByRole('group', { name: /Make a new active key/ })).toBeVisible()
  await page.screenshot({ path: info.outputPath('security-rotate.png'), fullPage: true })
})
