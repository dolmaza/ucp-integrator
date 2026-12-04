import { useState } from 'react'

export type StampTone = 'cleared' | 'pending' | 'refused' | 'void'

const tones = {
  cleared: 'text-cleared bg-cleared-wash',
  pending: 'text-pending bg-pending-wash',
  refused: 'text-refused bg-refused-wash',
  void: 'text-void bg-void-wash',
} satisfies Record<StampTone, string>

type StampProps = { tone: StampTone; children: string }

/**
 * The console's state mark: an inked rubber stamp. It sits still on first render and re-presses
 * when its tone or wording changes, so a state change is felt, not only read.
 */
export function Stamp({ tone, children }: StampProps) {
  const key = `${tone}:${children}`
  const [firstKey] = useState(key)

  return (
    <span
      key={key}
      className={`caps inline-block -rotate-4 ${key === firstKey ? '' : 'animate-stamp'} border-2 border-current px-2.5 py-1 text-sm leading-none font-extrabold tracking-[0.08em] uppercase [font-stretch:75%] ${tones[tone]}`}
    >
      {children}
    </span>
  )
}
