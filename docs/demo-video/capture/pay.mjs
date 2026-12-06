import { chromium } from 'playwright'
import { readFileSync } from 'node:fs'
const log = JSON.parse(readFileSync('capture/scenario.json','utf8'))
const url = log.at(-1).result.continue_url
const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1280, height: 800 } })
await p.goto(url); console.log(await p.locator('body').innerText())
await p.locator('button[value=approve]').click(); await p.waitForLoadState('networkidle')
console.log('->', p.url()); console.log((await p.locator('body').innerText()).slice(0,600))
await p.screenshot({ path: 'assets/ui/payment-return.png' })
await b.close()
