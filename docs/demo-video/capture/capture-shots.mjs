// Captures the specific real-UI states the video needs (ka locale, 1920x1080 @2x, full page).
import { chromium } from 'playwright'
import { readFileSync, mkdirSync } from 'node:fs'

const BASE = 'http://localhost:5173'
const OUT = 'assets/ui/'
mkdirSync(OUT, { recursive: true })
const log = JSON.parse(readFileSync('capture/scenario.json', 'utf8'))
const checkoutId = log.at(-1).result.id

const browser = await chromium.launch()
const ctx = await browser.newContext({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 2 })
await ctx.addInitScript(() => localStorage.setItem('ucp-admin.locale', 'ka'))
const page = await ctx.newPage()
await page.goto(BASE + '/login')
await page.locator('input[name=email]').fill('admin@local.dev')
await page.locator('input[type=password]').fill('Dev!Passw0rd')
await page.locator('button[type=submit]').click()
await page.waitForURL((u) => !u.pathname.startsWith('/login'))
await page.waitForLoadState('networkidle')

const style = '::-webkit-scrollbar{display:none} *{caret-color:transparent !important}'
async function go(path) {
  const base = path.split('?')[0]
  const link = page.locator(`a[href="${base}"]`).first()
  await link.click()
  if (path.includes('?')) await page.evaluate((p) => { history.pushState({}, '', p); dispatchEvent(new PopStateEvent('popstate')) }, path)
  await page.waitForLoadState('networkidle')
  await page.addStyleTag({ content: style })
  await settle()
}
async function settle() {
  await page.waitForFunction(() => !/იტვირთება/.test(document.body.innerText), null, { timeout: 15000 }).catch(() => {})
  await page.waitForTimeout(900)
}
async function shot(name, full = true) {
  await page.mouse.move(0, 0)
  await page.screenshot({ path: OUT + name + '.png', fullPage: full })
  console.log('shot', name)
}

const only = process.argv[2]?.split(',')
const want = (n) => !only || only.includes(n)

if (want('connector')) {
  await go('/connector')
  await shot('connector')
  for (const tab of ['ოპერაციები', 'კავშირი']) {
    const t = page.getByRole('tab', { name: tab }).or(page.getByRole('button', { name: tab, exact: true })).first()
    if (await t.count()) { await t.click(); await settle(); await shot('connector-' + (tab === 'ოპერაციები' ? 'operations' : 'connection')) }
  }
}
if (want('agents')) { await go('/agents'); await shot('agents') }
if (want('payments')) { await go('/payments'); await shot('payments') }
if (want('fulfillment')) { await go('/fulfillment'); await shot('fulfillment') }
if (want('identity')) { await go('/identity'); await shot('identity') }
if (want('security')) {
  await go('/security')
  // Show the production posture: signed requests only. UI state only, never saved.
  await page.getByText('მხოლოდ ხელმოწერილი მოთხოვნები', { exact: false }).first().click()
  await page.waitForTimeout(300)
  await shot('security-signed')
}
if (want('monitoring')) { await go('/monitoring'); await page.waitForTimeout(1500); await shot('monitoring') }
if (want('audit')) {
  await go('/audit')
  await shot('audit')
  const search = page.locator('main input[type=search], main input[type=text]').first()
  await search.fill(checkoutId)
  await search.press('Enter')
  await settle()
  await shot('audit-checkout')
  const row = page.locator('main a, main button').filter({ hasText: 'complete_checkout' }).first()
  if (await row.count()) { await row.click(); await settle(); await page.addStyleTag({ content: style }); await shot('audit-detail') }
}
await browser.close()
