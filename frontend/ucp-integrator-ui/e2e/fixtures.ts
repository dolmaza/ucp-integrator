import type { Page } from '@playwright/test'

export const admin = {
  id: '0b7c1f9e-3c1a-4d2e-9f00-2a1b3c4d5e6f',
  email: 'admin@local.dev',
  roles: ['Admin'],
  mustChangePassword: false,
  twoFactorEnabled: false,
}

const session = (profile: typeof admin) => ({
  accessToken: 'e2e-access-token',
  accessTokenExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
  profile,
})

/** Stands in for the gateway: no session until sign-in, then the given profile. */
export async function mockGateway(page: Page, profile = admin) {
  let signedIn = false
  let current = profile

  await page.route('**/health', (route) => route.fulfill({ status: 200, body: 'Healthy' }))
  await page.route('**/admin/auth/refresh', (route) =>
    signedIn
      ? route.fulfill({ json: session(current) })
      : route.fulfill({ status: 401, json: { title: 'No session' } }),
  )
  await page.route('**/admin/auth/login', (route) => {
    signedIn = true
    return route.fulfill({ json: session(current) })
  })
  await page.route('**/admin/auth/me', (route) => route.fulfill({ json: current }))
  await page.route('**/admin/auth/change-password', (route) => {
    current = { ...current, mustChangePassword: false }
    return route.fulfill({ json: session(current) })
  })
  await page.route('**/admin/connector', (route) =>
    route.fulfill({ status: 404, json: { title: 'No connector has been set up yet.', code: 'Connector.NotFound' } }),
  )
  await page.route('**/admin/monitoring/alerts', (route) =>
    route.fulfill({ json: { alerts: [], windowMinutes: 15, checkedAt: new Date().toISOString() } }),
  )
  await page.route('**/admin/auth/logout', (route) => {
    signedIn = false
    return route.fulfill({ status: 204 })
  })
}

export async function signIn(page: Page, email = admin.email) {
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password', { exact: true }).fill('Dev!Passw0rd')
  await page.getByRole('button', { name: 'Sign in' }).click()
}
