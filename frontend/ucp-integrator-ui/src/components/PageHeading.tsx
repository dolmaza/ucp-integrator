import type { ReactNode } from 'react'

export function PageHeading({ title, lede }: { title: string; lede: ReactNode }) {
  return (
    <div>
      <h1 className="text-2xl font-extrabold text-balance [font-stretch:85%]">{title}</h1>
      <p className="mt-2 max-w-[70ch] text-base text-pretty text-ink-muted">{lede}</p>
    </div>
  )
}

/** Shown instead of the edit controls to people who may read but not change these settings. */
export function ReadOnlyNote({ children }: { children: string }) {
  return <p className="border border-rule bg-sheet px-4 py-3 text-sm text-pretty text-ink-muted">{children}</p>
}
