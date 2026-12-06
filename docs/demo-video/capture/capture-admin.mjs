// Captures the real admin UI (Georgian locale) at 1920x1080 @2x for the video.
// Uses the seeded Development account from README.md (local stack only).
import { chromium } from 'playwright'
import { mkdirSync } from 'node:fs'

const BASE = 'http://localhost:5173'
const OUT = new URL('../assets/ui/', import.meta.url)
mkdirSync(OUT, { recursive: true })

const pages = (process.argv[2] ?? 'overview,connector,payments,agents,security,identity,monitoring,audit,orders,settings').split(',')

const browser = await chromium.launch()
const ctx = await browser.newContext({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 2, locale: 'ka-GE' })
await ctx.addInitScript(() => localStorage.setItem('ucp-admin.locale', 'ka'))
const page = await ctx.newPage()
await page.goto(BASE + '/login')
await page.locator('input[name=email]').waitFor()
await page.locator('input[name=email]').fill('admin@local.dev')
await page.locator('input[type=password]').fill('Dev!Passw0rd')
await page.locator('button[type=submit]').click()
await page.waitForURL((u) => !u.pathname.startsWith('/login'))
await page.waitForLoadState('networkidle')
await page.waitForTimeout(1000)
const routes = { overview: '/', connector: '/connector?tab=overview' }
for (const p of pages) {
  const [name, path] = p.includes('=') ? p.split('=') : [p, routes[p] ?? `/${p}`]
  const base = path.split('?')[0]
  const link = page.locator(`nav a[href="${base}"], aside a[href="${base}"]`).first()
  if (await link.count()) await link.click()
  else await page.evaluate((p) => { history.pushState({}, '', p); dispatchEvent(new PopStateEvent('popstate')) }, path)
  if (path.includes('?')) await page.evaluate((p) => { history.pushState({}, '', p); dispatchEvent(new PopStateEvent('popstate')) }, path)
  await page.waitForLoadState('networkidle')
  if (process.env.HIDE_SCROLL) await page.addStyleTag({ content: '::-webkit-scrollbar{display:none}' })
  await page.waitForTimeout(1200)
  await page.screenshot({ path: new URL(`${name}.png`, OUT).pathname.slice(1), fullPage: true })
  console.log('captured', name, page.url())
}
await browser.close()
