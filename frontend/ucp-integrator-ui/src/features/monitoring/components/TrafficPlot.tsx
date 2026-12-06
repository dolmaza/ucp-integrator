import { useId, useState, type KeyboardEvent } from 'react'
import { useTranslation } from 'react-i18next'
import type { MonitoringWindow, TrafficBucket } from '../api/monitoringApi'
import { bucketFormat, formatMs, niceCeiling } from '../model/traffic'

type TrafficPlotProps = { series: TrafficBucket[]; window: MonitoringWindow }

const columnsHeight = 'h-40'
const latencyHeight = 'h-20'

/**
 * Calls per bucket as stacked columns (served, rejected, failed) over the p95 line, sharing one crosshair. The
 * readout above names the bucket under the pointer or the keyboard (arrow keys); with nothing picked it reads the
 * latest bucket. Every figure is also in the table view below.
 */
export function TrafficPlot({ series, window }: TrafficPlotProps) {
  const { t, i18n } = useTranslation()
  const readoutId = useId()
  const [picked, setPicked] = useState<number | null>(null)
  const numbers = new Intl.NumberFormat(i18n.language)
  const when = bucketFormat(i18n.language, window)
  const last = series.length - 1
  const active = picked ?? last
  const bucket = series[active]

  const peak = niceCeiling(Math.max(...series.map((b) => b.requests), 0))
  const slowest = niceCeiling(Math.max(...series.map((b) => b.p95Ms ?? 0), 0))
  const labelEvery = Math.ceil(series.length / 6)

  const move = (event: KeyboardEvent) => {
    const step = { ArrowLeft: -1, ArrowRight: 1, Home: -active, End: last - active }[event.key]
    if (step === undefined) return
    event.preventDefault()
    setPicked(Math.min(last, Math.max(0, active + step)))
  }

  if (!bucket) return null

  return (
    <div className="flex flex-col gap-3">
      <p
        id={readoutId}
        aria-live="polite"
        className="flex flex-wrap items-baseline gap-x-4 gap-y-1 text-sm tabular-nums"
      >
        <span className="font-semibold">{when.format(new Date(bucket.start))}</span>
        <span>
          <strong className="font-bold">{numbers.format(bucket.requests)}</strong>{' '}
          <span className="text-ink-muted">{t('monitoring.traffic.calls', { count: bucket.requests })}</span>
        </span>
        <span>
          <strong className="font-bold">{numbers.format(bucket.rejected)}</strong>{' '}
          <span className="text-ink-muted">{t('monitoring.traffic.series.rejected')}</span>
        </span>
        <span>
          <strong className="font-bold">{numbers.format(bucket.failed)}</strong>{' '}
          <span className="text-ink-muted">{t('monitoring.traffic.series.failed')}</span>
        </span>
        <span>
          <strong className="font-bold">{formatMs(i18n.language, bucket.p95Ms)}</strong>{' '}
          <span className="text-ink-muted">p95</span>
        </span>
      </p>

      {/* A slider over the intervals: the arrow keys pick one, and its figures are read out above. */}
      <div
        role="slider"
        tabIndex={0}
        aria-label={t('monitoring.traffic.plotLabel')}
        aria-describedby={readoutId}
        aria-valuemin={0}
        aria-valuemax={last}
        aria-valuenow={active}
        aria-valuetext={when.format(new Date(bucket.start))}
        onKeyDown={move}
        // A mouse leaving lets the readout fall back to the latest interval; a tapped column stays picked.
        onPointerLeave={(event) => event.pointerType === 'mouse' && setPicked(null)}
        className="grid grid-cols-[3.5rem_minmax(0,1fr)] gap-x-2 outline-none focus-visible:outline-2 focus-visible:outline-offset-4 focus-visible:outline-navy-900"
      >
        <Axis top={numbers.format(peak)} mid={numbers.format(peak / 2)} className={columnsHeight} />
        <div className={`relative ${columnsHeight} border-b border-ink-muted`}>
          <Gridlines />
          <div className="absolute inset-0 flex items-end gap-px">
            {series.map((b, index) => {
              const ok = b.requests - b.rejected - b.failed
              return (
                <div
                  key={b.start}
                  onPointerEnter={() => setPicked(index)}
                  onPointerDown={() => setPicked(index)}
                  className={`relative flex h-full min-w-0 flex-1 flex-col justify-end ${index === active ? 'bg-paper' : ''}`}
                >
                  {/* Each segment's height is its share of the axis; a 1px sheet gap separates stacked fills. */}
                  <span className="block bg-refused" style={{ height: `${(b.failed / peak) * 100}%` }} />
                  {b.failed > 0 && b.rejected > 0 && <span className="block h-px shrink-0 bg-sheet" />}
                  <span className="hatch block" style={{ height: `${(b.rejected / peak) * 100}%` }} />
                  {b.rejected + b.failed > 0 && ok > 0 && <span className="block h-px shrink-0 bg-sheet" />}
                  <span className="block bg-navy-800" style={{ height: `${(ok / peak) * 100}%` }} />
                </div>
              )
            })}
          </div>
          <Crosshair index={active} count={series.length} />
        </div>

        <Axis top={formatMs(i18n.language, slowest)} mid={null} className={`${latencyHeight} mt-8`} />
        <div className={`relative mt-8 ${latencyHeight} border-b border-ink-muted`}>
          <Gridlines />
          <svg
            aria-hidden
            className="absolute inset-0 size-full overflow-visible"
            viewBox={`0 0 ${series.length} 100`}
            preserveAspectRatio="none"
          >
            {segments(series).map((points) => (
              <polyline
                key={points[0]?.[0]}
                points={points.map(([x, y]) => `${x + 0.5},${100 - (y / slowest) * 100}`).join(' ')}
                fill="none"
                className="stroke-navy-900"
                strokeWidth={2}
                vectorEffect="non-scaling-stroke"
                strokeLinejoin="round"
                strokeLinecap="round"
              />
            ))}
          </svg>
          <Crosshair index={active} count={series.length} />
          <div className="absolute inset-0 flex">
            {series.map((b, index) => (
              <div
                key={b.start}
                className="h-full flex-1"
                onPointerEnter={() => setPicked(index)}
                onPointerDown={() => setPicked(index)}
              />
            ))}
          </div>
        </div>

        <span aria-hidden />
        <div aria-hidden className="relative mt-1 h-4 text-xs text-ink-muted tabular-nums">
          {series.map((b, index) =>
            index % labelEvery === 0 ? (
              // Phones keep every other label, so the times never run into each other.
              <span
                key={b.start}
                className={`absolute whitespace-nowrap ${(index / labelEvery) % 2 === 1 ? 'hidden sm:inline' : ''}`}
                style={{ left: `${(index / series.length) * 100}%` }}
              >
                {when.format(new Date(b.start))}
              </span>
            ) : null,
          )}
        </div>
      </div>

      <ul className="flex flex-wrap gap-x-5 gap-y-1 text-xs text-ink-muted" aria-label={t('monitoring.traffic.legend')}>
        <LegendKey swatch="bg-navy-800" label={t('monitoring.traffic.legendKeys.served')} />
        <LegendKey swatch="hatch" label={t('monitoring.traffic.legendKeys.rejected')} />
        <LegendKey swatch="bg-refused" label={t('monitoring.traffic.legendKeys.failed')} />
        <li className="flex items-center gap-2">
          <span aria-hidden className="block h-0.5 w-4 bg-navy-900" />
          {t('monitoring.traffic.legendKeys.p95')}
        </li>
      </ul>
    </div>
  )
}

/** Runs of buckets that have a p95; a bucket without traffic breaks the line rather than dropping it to zero. */
function segments(series: TrafficBucket[]) {
  const runs: [number, number][][] = []
  let run: [number, number][] = []
  series.forEach((b, index) => {
    if (b.p95Ms === null) {
      if (run.length) runs.push(run)
      run = []
    } else {
      run.push([index, b.p95Ms])
    }
  })
  if (run.length) runs.push(run)
  // A lone point still draws: a hair-long segment, with round caps it reads as a dot.
  return runs.map((points) => {
    const [only] = points
    return points.length === 1 && only ? [only, [only[0] + 0.01, only[1]] as [number, number]] : points
  })
}

function Axis({ top, mid, className }: { top: string; mid: string | null; className: string }) {
  return (
    <div aria-hidden className={`relative text-right text-xs text-ink-muted tabular-nums ${className}`}>
      <span className="absolute top-0 right-0 -translate-y-1/2">{top}</span>
      {mid !== null && <span className="absolute top-1/2 right-0 -translate-y-1/2">{mid}</span>}
      <span className="absolute right-0 bottom-0 translate-y-1/2">0</span>
    </div>
  )
}

function Gridlines() {
  return (
    <div aria-hidden className="pointer-events-none absolute inset-0">
      <span className="absolute inset-x-0 top-0 border-t border-rule-soft" />
      <span className="absolute inset-x-0 top-1/2 border-t border-rule-soft" />
    </div>
  )
}

function Crosshair({ index, count }: { index: number; count: number }) {
  return (
    <span
      aria-hidden
      className="pointer-events-none absolute inset-y-0 w-px bg-navy-900/60"
      style={{ left: `${((index + 0.5) / count) * 100}%` }}
    />
  )
}

function LegendKey({ swatch, label }: { swatch: string; label: string }) {
  return (
    <li className="flex items-center gap-2">
      <span aria-hidden className={`block size-3 ${swatch}`} />
      {label}
    </li>
  )
}
