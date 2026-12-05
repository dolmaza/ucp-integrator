import { useId, type ReactNode } from 'react'

type SheetProps = {
  title: string
  /** Heading level inside the page: sheets on a tab are h2, sheets inside an operation are h3. */
  level?: 2 | 3
  intro?: ReactNode
  actions?: ReactNode
  children: ReactNode
  className?: string
  /**
   * A section of a larger sheet rather than a sheet of its own: no frame, ruled off from the section
   * below. The operation editor's Request, Mapping, Errors and Test are sections of one declaration.
   */
  flush?: boolean
  /** Anchor for in-page jumps (the operation editor's section strip). */
  id?: string
}

/** A ruled form sheet: heading block, a perforation, then the body. */
export function Sheet({ title, level = 2, intro, actions, children, className = '', flush = false, id }: SheetProps) {
  const headingId = useId()
  const Heading = level === 2 ? 'h2' : 'h3'
  const frame = flush ? 'scroll-mt-48 border-b border-rule last:border-b-0' : 'border border-rule bg-sheet'

  return (
    <section id={id} aria-labelledby={headingId} className={`min-w-0 ${frame} ${className}`}>
      <div className="flex flex-wrap items-start justify-between gap-x-4 gap-y-3 px-5 py-4 sm:px-6">
        <div className="min-w-0">
          <Heading id={headingId} tabIndex={-1} className="text-base font-bold text-balance outline-none">
            {title}
          </Heading>
          {intro && <div className="mt-1 max-w-[70ch] text-sm text-pretty text-ink-muted">{intro}</div>}
        </div>
        {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
      </div>
      <div aria-hidden className="border-t-2 border-dashed border-rule" />
      {children}
    </section>
  )
}
