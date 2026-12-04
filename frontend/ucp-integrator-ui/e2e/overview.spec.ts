import { expect, test } from '@playwright/test'

test('overview shows the app and the API status', async ({ page }) => {
  await page.route('**/alive', (route) => route.fulfill({ status: 200, body: 'Healthy' }))

  await page.goto('/')

  await expect(page.getByRole('heading', { name: 'UCP Integrator' })).toBeVisible()
  await expect(page.getByRole('status')).toHaveText('API: reachable')
})
