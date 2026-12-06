// Renders the README slides (slides/slides.html) to docs/images/readme-*.png at 1.5x.
import { chromium } from 'playwright'
import { mkdirSync } from 'node:fs'
import { pathToFileURL } from 'node:url'
import { resolve } from 'node:path'

const outDir = resolve('../images')
mkdirSync(outDir, { recursive: true })
const browser = await chromium.launch()
const page = await browser.newPage({ viewport: { width: 1600, height: 1100 }, deviceScaleFactor: 1.5 })
await page.goto(pathToFileURL(resolve('slides/slides.html')).href)
await page.evaluate(() => window.READY)
for (const id of ['problem', 'solution', 'flow']) {
  await page.locator('#' + id).screenshot({ path: `${outDir}/readme-${id}.png` })
  console.log('wrote', `docs/images/readme-${id}.png`)
}
await browser.close()
