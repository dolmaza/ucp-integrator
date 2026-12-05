import { expect, test } from '@playwright/test'
import { admin, mockGateway, signIn } from './fixtures.js'

test('an admin signs in, sees the overview and signs out', async ({ page }) => {
  await mockGateway(page)

  await page.goto('/')
  await expect(page).toHaveURL(/\/login\?redirect=/)
  await signIn(page)

  await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible()
  await expect(page.getByRole('status').filter({ hasText: 'Gateway API' })).toContainText('Online')
  await expect(page.getByRole('table')).toContainText('Connect the store platform')

  await page.getByRole('button', { name: /Account/ }).click()
  await page.getByRole('button', { name: 'Sign out' }).click()
  await expect(page.getByRole('heading', { name: 'Sign in' })).toBeVisible()
})

test('an account with a temporary password must set its own before entering', async ({ page }) => {
  await mockGateway(page, { ...admin, email: 'firstrun@local.dev', mustChangePassword: true })

  await page.goto('/login')
  await signIn(page, 'firstrun@local.dev')

  await expect(page.getByRole('heading', { name: 'Set your own password' })).toBeVisible()
  await page.goto('/')
  await expect(page).toHaveURL(/\/change-password$/)

  await page.getByLabel('Current password', { exact: true }).fill('Dev!Passw0rd')
  await page.getByLabel('New password', { exact: true }).fill('a long new passphrase')
  await page.getByLabel('Repeat new password', { exact: true }).fill('a long new passphrase')
  await page.getByRole('button', { name: 'Save password' }).click()

  await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible()
})

test('the console switches to Georgian and remembers it', async ({ page }) => {
  await mockGateway(page)

  await page.goto('/login')
  await page.getByRole('button', { name: 'Georgian' }).first().click()
  await expect(page.getByRole('heading', { level: 1 })).not.toHaveText('Sign in')
  await expect(page.locator('html')).toHaveAttribute('lang', 'ka')

  await page.reload()
  await expect(page.locator('html')).toHaveAttribute('lang', 'ka')
})

test('navigation lists every area, each one built', async ({ page, isMobile }) => {
  await mockGateway(page)
  await page.goto('/login')
  await signIn(page)
  await expect(page.getByRole('heading', { name: 'Overview' })).toBeVisible()

  if (isMobile) await page.getByRole('button', { name: 'Open menu' }).click()
  const nav = page.getByRole('navigation', { name: 'Main navigation' }).last()

  await expect(nav.getByRole('link', { name: 'Overview' })).toHaveAttribute('aria-current', 'page')
  await expect(nav.getByRole('link', { name: 'Connector' })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'Payments' })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'Fulfillment' })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'Agents' })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'Security' })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'Identity' })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'Monitoring' })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'Audit' })).toBeVisible()
  await expect(nav.getByRole('link', { name: 'Settings' })).toBeVisible()
  await expect(nav).not.toContainText('Arrives in phase')
  await expect(nav.getByRole('link')).toHaveCount(10)
})
