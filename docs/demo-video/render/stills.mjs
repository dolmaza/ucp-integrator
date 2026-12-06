// Renders still frames at given times for review: node render/stills.mjs 3 10 25 ...
import { chromium } from 'playwright'
import { mkdirSync } from 'node:fs'
import { pathToFileURL } from 'node:url'
import { resolve } from 'node:path'

const out = process.env.STILLS_DIR || resolve('out/stills')
mkdirSync(out, { recursive: true })
const url = pathToFileURL(resolve('scenes/index.html')).href + (process.env.NOLABEL ? '?nolabel' : '')
const browser = await chromium.launch()
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } })
page.on('console', (m) => m.type() === 'error' && console.log('console:', m.text()))
page.on('pageerror', (e) => console.log('pageerror:', e.message))
await page.goto(url)
await page.evaluate(() => window.READY)
for (const t of process.argv.slice(2).map(Number)) {
  await page.evaluate((t) => window.render(t), t)
  await page.screenshot({ path: `${out}/t${String(t).replace('.', '_')}.png` })
  console.log('still', t)
}
await browser.close()
