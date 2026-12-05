import { expect, test, type Page } from '@playwright/test'
import { admin, mockGateway, signIn } from './fixtures.js'
import { calls, refusedCall, refusedEntry, revealedPayload, summary } from './trafficData.js'

/** Nothing on the page scrolls sideways, phones included. (A string: the e2e project has no DOM types.) */
const fitsWidth = (page: Page) => page.evaluate<boolean>('document.documentElement.scrollWidth <= window.innerWidth')

async function mockMonitoring(page: Page) {
  await page.route('**/admin/webhooks/deliveries?*', (route) =>
    route.fulfill({ json: { items: [], total: 0, page: 1, pageSize: 25, counts: {} } }),
  )
  await page.route('**/admin/monitoring/summary?*', (route) => route.fulfill({ json: summary }))
  await page.route('**/admin/audit?*', (route) => route.fulfill({ json: { items: calls, nextCursor: 'older' } }))
  // The register remembers: once revealed, the entry lists the reveal it just recorded.
  let revealed = false
  await page.route(`**/admin/audit/${refusedCall.id}`, (route) =>
    route.fulfill({
      json: revealed
        ? {
            ...refusedEntry,
            reveals: [
              { adminEmail: 'admin@local.dev', revealedAt: revealedPayload.revealedAt },
              ...refusedEntry.reveals,
            ],
          }
        : refusedEntry,
    }),
  )
  await page.route(`**/admin/audit/${refusedCall.id}/reveal`, (route) => {
    revealed = true
    return route.fulfill({ json: revealedPayload })
  })
}

test('monitoring reads the day of agent traffic', async ({ page }, info) => {
  await mockGateway(page)
  await mockMonitoring(page)
  await page.goto('/monitoring')
  await signIn(page)

  const traffic = page.getByRole('region', { name: 'Agent calls' })
  await expect(traffic.getByRole('slider', { name: /Calls per interval/ })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Checkouts' })).toContainText('Completed')
  await expect(page.getByRole('region', { name: 'Store platform' })).toContainText('Failing')
  expect(await fitsWidth(page)).toBe(true)
  await page.screenshot({ path: info.outputPath('traffic.png'), fullPage: true })

  await page
    .getByRole('region', { name: 'Where the calls went' })
    .getByRole('link', { name: 'complete_checkout' })
    .click()
  await expect(page).toHaveURL(/\/audit\?operation=complete_checkout/)
  await expect(page.getByRole('combobox', { name: 'Operation' })).toHaveValue('complete_checkout')
})

test('an admin reveals one audited call, and the reveal is recorded', async ({ page }, info) => {
  await mockGateway(page)
  await mockMonitoring(page)
  await page.goto('/audit')
  await signIn(page)

  await expect(page.getByRole('heading', { name: 'Audit log', level: 1 })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Older' })).toBeEnabled()
  expect(await fitsWidth(page)).toBe(true)
  await page.screenshot({ path: info.outputPath('audit.png'), fullPage: true })

  await page.getByRole('link', { name: 'complete_checkout' }).first().click()
  await expect(page.getByRole('heading', { name: 'complete_checkout', level: 1 })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Request (masked)' })).toContainText('n•••@example.ge')
  await page.screenshot({ path: info.outputPath('entry.png'), fullPage: true })

  await page.getByRole('button', { name: 'Reveal personal data' }).click()
  await page.getByRole('button', { name: 'Reveal and record' }).click()
  await expect(page.getByRole('region', { name: 'Request', exact: true })).toContainText('nino@example.ge')
  await expect(page.getByRole('region', { name: 'Reveals' })).toContainText('admin@local.dev')
  expect(await fitsWidth(page)).toBe(true)
  await page.screenshot({ path: info.outputPath('revealed.png'), fullPage: true })
})

test('a viewer reads audited calls masked, without a reveal', async ({ page }) => {
  await mockGateway(page, { ...admin, email: 'viewer@local.dev', roles: ['Viewer'] })
  await mockMonitoring(page)
  await page.goto(`/audit/${refusedCall.id}`)
  await signIn(page, 'viewer@local.dev')

  await expect(page.getByRole('heading', { name: 'complete_checkout', level: 1 })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Reveal personal data' })).toHaveCount(0)
})

test('the overview lists what needs attention', async ({ page }, info) => {
  await mockGateway(page)
  await page.route('**/admin/monitoring/alerts', (route) =>
    route.fulfill({
      json: {
        alerts: [
          { code: 'gateway_errors', severity: 'critical', value: 0.08, threshold: 0.05 },
          { code: 'slow_responses', severity: 'warning', value: 2380, threshold: 2000 },
        ],
        windowMinutes: 15,
        checkedAt: new Date().toISOString(),
      },
    }),
  )
  await page.goto('/')
  await signIn(page)

  const sheet = page.getByRole('region', { name: 'Needs attention' })
  await expect(sheet).toContainText('Agent calls are failing')
  await expect(sheet).toContainText('8% of calls failed with a gateway error, above 5%.')
  await expect(sheet.getByRole('link', { name: 'Open agent traffic' })).toHaveAttribute('href', '/monitoring#traffic')
  await page.screenshot({ path: info.outputPath('overview.png'), fullPage: true })
})
