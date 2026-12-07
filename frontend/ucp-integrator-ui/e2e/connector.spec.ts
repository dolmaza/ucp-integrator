import { expect, test, type Page } from '@playwright/test'
import { connector, contracts, runs, templates, versions } from '../src/features/connector/test/connectorFixtures.js'
import { mockGateway, signIn } from './fixtures.js'

/** The gateway's connector API as a small state machine: credential → full test → publish. */
async function mockConnector(page: Page) {
  const state = { secretStored: false, status: 'draft', active: 1 }
  const summary = () => ({
    ...connector,
    activeVersion: state.active,
    openDraftVersion: state.status === 'published' ? null : 2,
    versions: connector.versions.map((v) =>
      v.number === 2
        ? { ...v, status: state.status, isActive: state.active === 2 }
        : { ...v, isActive: state.active === 1 },
    ),
  })
  const draft = () => ({
    ...versions[2],
    status: state.status,
    isActive: state.active === 2,
    missingSecrets: state.secretStored ? [] : ['mock-shop-api-key'],
  })

  await page.route(/\/admin\/connector$/, (route) => route.fulfill({ json: summary() }))
  await page.route(/\/admin\/connector\/templates$/, (route) => route.fulfill({ json: templates }))
  await page.route(/\/admin\/connector\/operations$/, (route) => route.fulfill({ json: contracts }))
  await page.route(/\/admin\/connector\/versions\/1$/, (route) => route.fulfill({ json: versions[1] }))
  await page.route(/\/admin\/connector\/versions\/2$/, (route) => route.fulfill({ json: draft() }))
  await page.route(/\/admin\/connector\/versions\/\d+\/test-runs/, (route) => {
    if (route.request().method() === 'GET') return route.fulfill({ json: runs })
    state.status = 'tested'
    const run = {
      ...runs[0],
      kind: 'full',
      results: [runs[0]?.results[0], { ...runs[0]?.results[0], operationKey: 'cart.create' }],
    }
    return route.fulfill({ json: { run, versionStatus: 'tested' } })
  })
  await page.route(/\/admin\/connector\/versions\/2\/publish$/, (route) => {
    state.status = 'published'
    state.active = 2
    return route.fulfill({ status: 204 })
  })
  await page.route(/\/admin\/secrets(\/.*)?$/, (route) => {
    if (route.request().method() === 'PUT') {
      state.secretStored = true
      return route.fulfill({ status: 204 })
    }
    return route.fulfill({
      json: state.secretStored
        ? [{ name: 'mock-shop-api-key', updatedAt: '2026-12-05T10:00:00+00:00', allowedHosts: [] }]
        : [],
    })
  })
}

test('an integrator stores the credential, tests the draft and publishes it', async ({ page }) => {
  await mockGateway(page)
  await mockConnector(page)
  await page.goto('/login')
  await signIn(page)
  await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible()

  await page.goto('/connector')
  await expect(page.getByRole('heading', { level: 1, name: 'Mock shop' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'What v2 can do' })).toBeVisible()

  await page.getByRole('link', { name: 'Store the credential' }).click()
  await expect(page.getByLabel('Name', { exact: true })).toHaveValue('mock-shop-api-key')
  await page.getByLabel('Value', { exact: true }).fill('mock-shop-dev-key')
  await page.getByRole('button', { name: 'Store credential' }).click()
  await expect(page.getByText('mock-shop-api-key stored.')).toBeVisible()
  await expect(page.getByText(/these credentials are stored/)).toBeHidden()

  await page.getByRole('button', { name: 'Test all operations' }).click()
  await expect(page.getByText('All 2 operations passed. This version can be published.')).toBeVisible()

  await page.getByRole('button', { name: 'Publish', exact: true }).click()
  await page.getByRole('button', { name: 'Publish now' }).click()
  await expect(page.getByText('v2 is live.')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Start a draft from v2' })).toBeVisible()
})

test('click-to-map fills the focused field from the sample response', async ({ page }) => {
  await mockGateway(page)
  await mockConnector(page)
  await page.goto('/login')
  await signIn(page)
  await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible()

  await page.goto('/connector?tab=operations&op=catalog.search')
  const title = page.getByRole('textbox', { name: 'JSONPath for title' })
  await title.click()
  await page.getByRole('button', { name: 'Map $.data[0].name' }).click()

  await expect(title).toHaveValue('$.name')
  await expect(page.getByRole('button', { name: 'Save changes' })).toBeVisible()
})
