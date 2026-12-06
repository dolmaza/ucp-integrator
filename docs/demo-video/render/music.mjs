// Composes a soft background bed for the video (synthesised, so no licence is needed).
// Writes out/music.wav (48 kHz stereo 16-bit). Mixed under the effects by: node render/render.mjs --music out/music.wav
//   0–20 s   problem: a minor pad, no pulse
//   20–52 s  the gateway: the harmony opens to major, bass enters
//   52–110 s the demo: a quiet plucked arpeggio keeps time
//   110–120  close: resolves to C major and rings out
import { writeFileSync, mkdirSync } from 'node:fs'

const SR = 48000, DUR = 120, N = DUR * SR
const L = new Float32Array(N), R = new Float32Array(N)
const hz = (m) => 440 * Math.pow(2, (m - 69) / 12)
const n = (s) => ({ C: 0, D: 2, E: 4, F: 5, G: 7, A: 9, B: 11 }[s[0]] + (s[1] === 'b' ? -1 : 0) + 12 * (+s.at(-1) + 1))

// chord, start, length (seconds)
const SECTIONS = [
  ...[['A2', 'E3', 'G3', 'C4'], ['F2', 'C3', 'A3', 'E4'], ['A2', 'E3', 'G3', 'C4'], ['E2', 'B2', 'A3', 'D4']].map((c, i) => [c, i * 5, 5]),
]
const LOOP = [['F2', 'C3', 'A3', 'E4'], ['C3', 'G3', 'C4', 'E4'], ['A2', 'E3', 'G3', 'C4'], ['G2', 'D3', 'B3', 'D4']]
for (let t = 20, i = 0; t < 110; t += 5, i++) SECTIONS.push([LOOP[i % 4], t, 5])
SECTIONS.push([['F2', 'C3', 'A3', 'E4'], 110, 3], [['C2', 'G2', 'E3', 'G3', 'D4'], 113, 7])

// a soft, rounded wavetable: odd-leaning harmonics with a fast roll-off
const TW = 4096, table = new Float32Array(TW)
for (let i = 0; i < TW; i++) { let v = 0; for (let h = 1; h <= 7; h++) v += Math.sin(2 * Math.PI * h * i / TW) / (h * h * (h % 2 ? 1 : 1.8)); table[i] = v * 0.8 }

function pad(midi, t0, len, gain) {
  const a = 1.6, r = 2.2, i0 = Math.round(t0 * SR), n1 = Math.round((len + r) * SR)
  for (const [det, pan] of [[-0.06, -0.6], [0.0, 0], [0.07, 0.6]]) {
    const inc = hz(midi + det) * TW / SR; let ph = Math.random() * TW, lp = 0
    const gl = Math.cos((pan + 1) * Math.PI / 4), gr = Math.sin((pan + 1) * Math.PI / 4)
    for (let i = 0; i < n1 && i0 + i < N; i++) {
      const t = i / SR
      const env = Math.min(1, t / a) * (t > len ? Math.max(0, 1 - (t - len) / r) : 1)
      const s = table[ph | 0]; ph += inc; if (ph >= TW) ph -= TW
      lp += 0.06 * (s - lp)
      const v = lp * env * gain
      L[i0 + i] += v * gl; R[i0 + i] += v * gr
    }
  }
}
function pluck(midi, t0, gain, pan) {
  const i0 = Math.round(t0 * SR), n1 = Math.round(1.6 * SR), f = hz(midi)
  const gl = Math.cos((pan + 1) * Math.PI / 4), gr = Math.sin((pan + 1) * Math.PI / 4)
  for (let i = 0; i < n1 && i0 + i < N; i++) {
    const t = i / SR
    const v = (Math.sin(2 * Math.PI * f * t) + 0.25 * Math.sin(4 * Math.PI * f * t) * Math.exp(-t * 6)) * Math.exp(-t * 3.2) * Math.min(1, t / 0.004) * gain
    L[i0 + i] += v * gl; R[i0 + i] += v * gr
  }
}
function bass(midi, t0, len, gain) {
  const i0 = Math.round(t0 * SR), n1 = Math.round((len + 0.8) * SR), f = hz(midi)
  for (let i = 0; i < n1 && i0 + i < N; i++) {
    const t = i / SR, env = Math.min(1, t / 0.4) * (t > len ? Math.max(0, 1 - (t - len) / 0.8) : 1)
    const v = Math.sin(2 * Math.PI * f * t) * env * gain
    L[i0 + i] += v; R[i0 + i] += v
  }
}

let seed = 7
const rnd = () => ((seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296)
for (const [chord, t0, len] of SECTIONS) {
  const ms = chord.map(n)
  const padGain = t0 < 20 ? 0.055 : 0.06
  ms.forEach((m) => pad(m, t0, len, padGain))
  if (t0 >= 20) bass(ms[0], t0, len, 0.09)
  if (t0 >= 52 && t0 < 113) { // eighth-note arpeggio at 96 bpm, an octave up, a few notes left out
    const step = 60 / 96 / 2, tones = [ms[1] + 12, ms[2] + 12, ms[3] + 12, ms[2] + 12, ms[1] + 24, ms[3] + 12]
    for (let k = 0, t = t0; t < t0 + len - 0.01; t += step, k++) {
      if (rnd() < 0.22) continue
      pluck(tones[k % tones.length], t, (k % 4 === 0 ? 0.05 : 0.032) * (0.85 + rnd() * 0.3), (k % 2 ? 0.35 : -0.35))
    }
  }
}

// a plain Schroeder reverb for air
function reverb(x, combs, wet) {
  const out = new Float32Array(x.length)
  for (const d of combs) { const b = new Float32Array(d); let j = 0; for (let i = 0; i < x.length; i++) { const y = b[j]; b[j] = x[i] + y * 0.82; out[i] += y; j = (j + 1) % d } }
  for (const d of [556, 441]) { const b = new Float32Array(d); let j = 0; for (let i = 0; i < x.length; i++) { const y = b[j]; const v = out[i] + y * 0.5; b[j] = v; out[i] = y - v * 0.5; j = (j + 1) % d } }
  for (let i = 0; i < x.length; i++) x[i] += out[i] * wet / combs.length
}
reverb(L, [1557, 1617, 1491, 1422], 0.9)
reverb(R, [1617, 1557, 1422, 1491], 0.9)

let peak = 0
for (let i = 0; i < N; i++) {
  const g = Math.min(1, i / SR / 1.5) * Math.min(1, (DUR - i / SR) / 2.5) // fade in and out
  L[i] *= g; R[i] *= g; peak = Math.max(peak, Math.abs(L[i]), Math.abs(R[i]))
}
const norm = 0.8 / peak
const data = Buffer.alloc(N * 4)
for (let i = 0; i < N; i++) { data.writeInt16LE(Math.round(L[i] * norm * 32767), i * 4); data.writeInt16LE(Math.round(R[i] * norm * 32767), i * 4 + 2) }
const hdr = Buffer.alloc(44)
hdr.write('RIFF', 0); hdr.writeUInt32LE(36 + data.length, 4); hdr.write('WAVE', 8); hdr.write('fmt ', 12)
hdr.writeUInt32LE(16, 16); hdr.writeUInt16LE(1, 20); hdr.writeUInt16LE(2, 22); hdr.writeUInt32LE(SR, 24)
hdr.writeUInt32LE(SR * 4, 28); hdr.writeUInt16LE(4, 32); hdr.writeUInt16LE(16, 34); hdr.write('data', 36); hdr.writeUInt32LE(data.length, 40)
mkdirSync('out', { recursive: true })
writeFileSync('out/music.wav', Buffer.concat([hdr, data]))
console.log('music.wav', DUR + 's')
