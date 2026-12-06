import type { MonitoringWindow } from '../api/monitoringApi'

/** A share as a percentage, or null when there is nothing to divide. */
export const share = (part: number, whole: number) => (whole > 0 ? part / whole : null)

/** "Nice" round ceiling for an axis: 1, 2, 2.5 or 5 times a power of ten, so gridlines land on readable figures. */
export function niceCeiling(value: number) {
  if (value <= 0) return 1
  const power = 10 ** Math.floor(Math.log10(value))
  const step = [1, 2, 2.5, 5, 10].find((s) => s * power >= value) ?? 10
  return step * power
}

/** How a bucket's start is labelled under its column: time of day for short windows, day and time for a week. */
export function bucketFormat(language: string, window: MonitoringWindow) {
  return new Intl.DateTimeFormat(
    language,
    window === '7d' ? { weekday: 'short', hour: '2-digit', minute: '2-digit' } : { hour: '2-digit', minute: '2-digit' },
  )
}

/** Milliseconds as an operator reads them: 840 ms, 1.2 s. */
export function formatMs(language: string, ms: number | null) {
  if (ms === null) return '—'
  return ms < 1000
    ? `${new Intl.NumberFormat(language, { maximumFractionDigits: 0 }).format(ms)} ms`
    : `${new Intl.NumberFormat(language, { maximumFractionDigits: 1 }).format(ms / 1000)} s`
}
