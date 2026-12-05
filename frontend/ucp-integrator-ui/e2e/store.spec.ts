import { expect, test, type Page } from '@playwright/test'
import { mockGateway, signIn } from './fixtures.js'

const settings = {
  revision: 0,
  name: 'Supra',
  currency: 'GEL',
  storefrontUrl: 'https://supra.ge',
  termsUrl: null,
  privacyUrl: null,
  buyerFields: { contact: 'emailOrPhone', fullName: true, personalId: false, district: false, landmark: false },
}

const rules = {
  revision: 2,
  currency: 'GEL',
  connectorQuotesFulfillment: false,
  rates: [
    {
      id: 'tbilisi',
      title: 'Courier, Tbilisi',
      kind: 'delivery',
      priceMinor: 500,
      areas: ['Tbilisi'],
      freeFromMinor: 10000,
      estimate: 'next day',
      pickupAddress: null,
    },
    {
      id: 'vake',
      title: 'Pick up in Vake',
      kind: 'pickup',
      priceMinor: 0,
      areas: [],
      freeFromMinor: null,
      estimate: 'from tomorrow',
      pickupAddress: '12 Chavchavadze Ave',
    },
  ],
}

/** The settings API: PUT echoes the body with the next revision, as the gateway does. */
async function mockStore(page: Page) {
  const saved: unknown[] = []
  for (const [path, initial] of [
    ['store-settings', settings],
    ['shipping-rules', rules],
  ] as const) {
    let current: Record<string, unknown> = { ...initial }
    await page.route(new RegExp(`/admin/${path}$`), async (route) => {
      if (route.request().method() === 'PUT') {
        const body = route.request().postDataJSON() as Record<string, unknown>
        saved.push(body)
        current = { ...current, ...body, revision: Number(body.revision) + 1 }
      }
      return route.fulfill({ json: current })
    })
  }
  return saved
}

test('store settings save buyer-field requirements', async ({ page }, info) => {
  await mockGateway(page)
  const saved = await mockStore(page)
  await page.goto('/settings')
  await signIn(page)

  await expect(page.getByRole('heading', { name: 'Store settings', level: 1 })).toBeVisible()
  await page.screenshot({ path: info.outputPath('settings.png'), fullPage: true })

  await page.getByLabel('Personal ID or passport number').check()
  await page.getByRole('radio', { name: /^Phone/ }).check()
  const bar = page.getByRole('region', { name: 'Unsaved changes' })
  await expect(bar).toBeVisible()
  await page.screenshot({ path: info.outputPath('settings-dirty.png'), fullPage: true })

  await bar.getByRole('button', { name: 'Save' }).click()
  await expect(bar).toBeHidden()
  expect(saved).toHaveLength(1)
  expect(saved[0]).toMatchObject({ revision: 0, buyerFields: { contact: 'phone', personalId: true } })
})

test('a bad store link is caught before saving', async ({ page }) => {
  await mockGateway(page)
  const saved = await mockStore(page)
  await page.goto('/settings')
  await signIn(page)

  await page.getByLabel('Terms of sale').fill('supra.ge/terms')
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('Enter a full address starting with https://')).toBeVisible()
  expect(saved).toHaveLength(0)
})

test('fallback shipping options are edited as numbered lines', async ({ page }, info) => {
  await mockGateway(page)
  const saved = await mockStore(page)
  await page.goto('/fulfillment')
  await signIn(page)

  await expect(page.getByText('In use', { exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: /Courier, Tbilisi/ })).toBeVisible()
  await page.screenshot({ path: info.outputPath('fulfillment.png'), fullPage: true })

  await page.getByRole('button', { name: 'Add delivery' }).click()
  await page.getByRole('button', { name: 'Save' }).click()
  await expect(page.getByText('Required.').first()).toBeVisible()
  await page.screenshot({ path: info.outputPath('fulfillment-errors.png'), fullPage: true })
  expect(saved).toHaveLength(0)

  const line = page
    .getByRole('listitem')
    .filter({ has: page.getByLabel('Option id') })
    .last()
  await line.getByLabel('Title shown to buyers').fill('Courier, regions')
  await line.getByLabel('Price (GEL)').fill('10')
  await line.getByLabel('Delivers to').fill('Batumi, Kutaisi')
  await page.getByRole('button', { name: 'Save' }).click()

  await expect(page.getByRole('region', { name: 'Unsaved changes' })).toBeHidden()
  expect(saved[0]).toMatchObject({
    revision: 2,
    rates: [
      { id: 'tbilisi' },
      { id: 'vake', pickupAddress: '12 Chavchavadze Ave' },
      { id: 'delivery-1', title: 'Courier, regions', priceMinor: 1000, areas: ['Batumi', 'Kutaisi'] },
    ],
  })
})
