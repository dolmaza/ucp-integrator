import type { ReactNode } from 'react'
import { Stamp, type StampTone } from '@/components/Stamp'

type StatusFieldProps = {
  label: string
  tone: StampTone
  stamp: string
  detail: string
  live?: boolean
  children?: ReactNode
}

export function StatusField({ label, tone, stamp, detail, live = false, children }: StatusFieldProps) {
  return (
    <div className="flex flex-col gap-4 px-5 py-5 sm:px-6" {...(live && { role: 'status', 'aria-live': 'polite' })}>
      <div className="flex items-start justify-between gap-4">
        <dt className="text-sm font-bold">{label}</dt>
        <dd className="shrink-0">
          <Stamp tone={tone}>{stamp}</Stamp>
        </dd>
      </div>
      <dd className="text-sm text-pretty text-ink-muted">{detail}</dd>
      {children && <dd>{children}</dd>}
    </div>
  )
}
