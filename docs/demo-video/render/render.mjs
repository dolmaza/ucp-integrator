// Renders the timeline frame by frame and encodes H.264 + AAC with ffmpeg-static.
//   node render/render.mjs              -> out/ucp-integrator-demo.mp4 (with "demo scenario" label)
//   node render/render.mjs --nolabel    -> out/ucp-integrator-demo-nolabel.mp4
//   node render/render.mjs --music track.mp3   (optional music bed, mixed under the effects)
import { chromium } from 'playwright'
import { spawn } from 'node:child_process'
import { pathToFileURL } from 'node:url'
import { resolve } from 'node:path'
import ffmpeg from 'ffmpeg-static'

const args = process.argv.slice(2)
const nolabel = args.includes('--nolabel')
const music = args.includes('--music') ? args[args.indexOf('--music') + 1] : null
const FPS = 30
const out = resolve(`out/ucp-integrator-demo${nolabel ? '-nolabel' : ''}.mp4`)

const browser = await chromium.launch()
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 } })
await page.goto(pathToFileURL(resolve('scenes/index.html')).href + (nolabel ? '?nolabel' : ''))
await page.evaluate(() => window.READY)
const duration = await page.evaluate(() => window.DURATION)
const frames = Math.round(duration * FPS)

const audioIn = music
  ? ['-i', resolve('out/sfx.wav'), '-i', resolve(music), '-filter_complex', '[2:a]volume=0.32,afade=t=out:st=' + (duration - 3) + ':d=3[m];[1:a][m]amix=inputs=2:duration=first:normalize=0[a]', '-map', '0:v', '-map', '[a]']
  : ['-i', resolve('out/sfx.wav'), '-map', '0:v', '-map', '1:a']
const ff = spawn(ffmpeg, ['-y', '-f', 'image2pipe', '-framerate', String(FPS), '-c:v', 'mjpeg', '-i', '-', ...audioIn,
  '-c:v', 'libx264', '-preset', 'slow', '-crf', '20', '-pix_fmt', 'yuv420p', '-tune', 'stillimage', '-r', String(FPS),
  '-c:a', 'aac', '-b:a', '192k', '-t', String(duration), '-movflags', '+faststart', out], { stdio: ['pipe', 'ignore', 'pipe'] })
let errTail = ''
ff.stderr.on('data', (d) => { errTail = (errTail + d).slice(-2000) })

const cdp = await page.context().newCDPSession(page)
const t0 = Date.now()
for (let f = 0; f < frames; f++) {
  await page.evaluate((t) => window.render(t), f / FPS)
  const { data } = await cdp.send('Page.captureScreenshot', { format: 'jpeg', quality: 94 })
  if (!ff.stdin.write(Buffer.from(data, 'base64'))) await new Promise((r) => ff.stdin.once('drain', r))
  if (f % 300 === 0) console.log(`frame ${f}/${frames} · ${((Date.now() - t0) / 1000).toFixed(0)}s`)
}
ff.stdin.end()
const code = await new Promise((r) => ff.on('close', r))
await browser.close()
if (code !== 0) { console.error(errTail); process.exit(code) }
console.log('wrote', out)
