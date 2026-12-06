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
    <li className="px-5 py-5 sm:px-6">
      {/* The live region sits inside the item so the list keeps its semantics. */}
      <div className="flex flex-col gap-4" {...(live && { role: 'status', 'aria-live': 'polite' })}>
        <div className="flex items-start justify-between gap-4">
          <h3 className="text-sm font-bold">{label}</h3>
          <Stamp tone={tone}>{stamp}</Stamp>
        </div>
        <p className="text-sm text-pretty text-ink-muted">{detail}</p>
        {children}
      </div>
    </li>
  )
}
