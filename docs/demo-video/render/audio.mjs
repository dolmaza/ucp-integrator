// Synthesises the sound-effects track from the timeline's cues (no samples, no licences needed).
// Writes out/sfx.wav: 48 kHz stereo 16-bit, DURATION seconds. Music is left to the user (see README).
import { chromium } from 'playwright'
import { writeFileSync, mkdirSync } from 'node:fs'
import { pathToFileURL } from 'node:url'
import { resolve } from 'node:path'

const browser = await chromium.launch()
const page = await browser.newPage()
await page.goto(pathToFileURL(resolve('scenes/index.html')).href)
await page.evaluate(() => window.READY)
const { cues, duration } = await page.evaluate(() => ({ cues: window.CUES, duration: window.DURATION }))
await browser.close()

const SR = 48000
const N = Math.ceil(duration * SR)
const L = new Float32Array(N), R = new Float32Array(N)
let seed = 12345
const rnd = () => ((seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296) * 2 - 1

function add(buf, at, pan, gain) {
  const i0 = Math.round(at * SR)
  const gl = gain * Math.cos((pan + 1) * Math.PI / 4), gr = gain * Math.sin((pan + 1) * Math.PI / 4)
  for (let i = 0; i < buf.length && i0 + i < N; i++) { L[i0 + i] += buf[i] * gl; R[i0 + i] += buf[i] * gr }
}
const len = (s) => Math.round(s * SR)
function lowpass(x, a) { let y = 0; return x.map((v) => (y += a * (v - y))) }
function highpass(x, a) { let lp = 0; return x.map((v) => v - (lp += a * (v - lp))) }

const SFX = {
  key() { // soft keyboard click, slightly different every time
    const n = len(0.035), b = new Float32Array(n), f = 2200 + rnd() * 600
    for (let i = 0; i < n; i++) { const t = i / SR; b[i] = (rnd() * 0.6 + Math.sin(2 * Math.PI * f * t) * 0.4) * Math.exp(-t * 180) }
    return highpass(b, 0.25)
  },
  tick() { // wooden ledger tick
    const n = len(0.06), b = new Float32Array(n)
    for (let i = 0; i < n; i++) { const t = i / SR; b[i] = (Math.sin(2 * Math.PI * 1650 * t) * 0.6 + Math.sin(2 * Math.PI * 820 * t) * 0.4) * Math.exp(-t * 90) }
    return b
  },
  soft() { const b = SFX.tick(); return b.map((v) => v * 0.5) },
  send() { // short rising whup
    const n = len(0.11), b = new Float32Array(n); let ph = 0
    for (let i = 0; i < n; i++) { const t = i / SR; const f = 420 + 700 * (t / 0.11); ph += 2 * Math.PI * f / SR; b[i] = Math.sin(ph) * Math.sin(Math.PI * t / 0.11) * 0.5 }
    return b
  },
  click() { // mouse button down/up
    const n = len(0.05), b = new Float32Array(n)
    for (const off of [0, 0.028]) { const o = len(off); for (let i = 0; i < len(0.008); i++) b[o + i] += rnd() * Math.exp(-i / SR * 900) * (off ? 0.6 : 1) }
    return highpass(b, 0.4)
  },
  stamp() { // rubber stamp: low thump + paper slap
    const n = len(0.32), b = new Float32Array(n); let ph = 0
    const noise = lowpass(Float32Array.from({ length: n }, () => rnd()), 0.18)
    for (let i = 0; i < n; i++) {
      const t = i / SR; const f = 95 - 45 * Math.min(1, t / 0.12); ph += 2 * Math.PI * f / SR
      b[i] = Math.sin(ph) * Math.exp(-t * 22) * 1.0 + noise[i] * Math.exp(-t * 55) * 1.4
    }
    return b
  },
  paper() { // page turn: filtered noise swell
    const n = len(0.45), b = lowpass(Float32Array.from({ length: n }, () => rnd()), 0.09)
    return b.map((v, i) => { const t = i / n; return v * Math.sin(Math.PI * Math.pow(t, 0.6)) * 0.7 })
  },
  slide() { const n = len(0.28), b = lowpass(Float32Array.from({ length: n }, () => rnd()), 0.06); return b.map((v, i) => v * Math.sin(Math.PI * i / n) * 0.55) },
  barrier() { // the boom lifting: a low glide with a light ratchet
    const n = len(0.5), b = new Float32Array(n); let ph = 0
    for (let i = 0; i < n; i++) {
      const t = i / SR; const f = 110 + 90 * (t / 0.5); ph += 2 * Math.PI * f / SR
      const env = Math.sin(Math.PI * Math.min(1, t / 0.5)) * 0.45
      const ratchet = (Math.floor(t * 38) % 2 === 0 && (t * 38) % 1 < 0.08) ? rnd() * 0.5 : 0
      b[i] = Math.sin(ph) * env + ratchet * env
    }
    return b
  },
}

const base = { key: 0.22, tick: 0.30, soft: 0.22, send: 0.25, click: 0.35, stamp: 0.75, paper: 0.18, slide: 0.16, barrier: 0.5 }
for (const c of cues) {
  const fn = SFX[c.kind]; if (!fn) continue
  const pan = c.kind === 'key' ? rnd() * 0.15 : c.kind === 'stamp' ? 0.05 : rnd() * 0.25
  add(fn(), c.t, pan, base[c.kind] * c.gain)
}
// a short room: two quiet early reflections
for (const [d, g] of [[0.023, 0.18], [0.041, 0.1]]) {
  const o = len(d)
  for (let i = N - 1; i >= o; i--) { L[i] += R[i - o] * g; R[i] += L[i - o] * g }
}
let peak = 0
for (let i = 0; i < N; i++) peak = Math.max(peak, Math.abs(L[i]), Math.abs(R[i]))
const norm = peak > 0 ? 0.6 / peak : 1 // about -4.4 dBFS peak

const data = Buffer.alloc(N * 4)
for (let i = 0; i < N; i++) {
  data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, L[i] * norm)) * 32767), i * 4)
  data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, R[i] * norm)) * 32767), i * 4 + 2)
}
const hdr = Buffer.alloc(44)
hdr.write('RIFF', 0); hdr.writeUInt32LE(36 + data.length, 4); hdr.write('WAVE', 8); hdr.write('fmt ', 12)
hdr.writeUInt32LE(16, 16); hdr.writeUInt16LE(1, 20); hdr.writeUInt16LE(2, 22); hdr.writeUInt32LE(SR, 24)
hdr.writeUInt32LE(SR * 4, 28); hdr.writeUInt16LE(4, 32); hdr.writeUInt16LE(16, 34); hdr.write('data', 36); hdr.writeUInt32LE(data.length, 40)
mkdirSync('out', { recursive: true })
writeFileSync('out/sfx.wav', Buffer.concat([hdr, data]))
console.log(`sfx.wav: ${cues.length} cues, ${duration}s`)
