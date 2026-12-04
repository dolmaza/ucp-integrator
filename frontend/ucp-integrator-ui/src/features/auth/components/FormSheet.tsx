import type { ReactNode } from 'react'

type FormSheetProps = { title: string; intro: string; badge?: ReactNode; children: ReactNode }

/** A ruled form sheet: heading block, a perforation, then the fields. */
export function FormSheet({ title, intro, badge, children }: FormSheetProps) {
  return (
    <section className="w-full max-w-md border border-rule bg-sheet" aria-labelledby="form-sheet-title">
      <div className="px-6 pt-7 pb-6 sm:px-8">
        {badge && <div className="mb-4">{badge}</div>}
        <h1 id="form-sheet-title" className="text-2xl font-extrabold text-balance [font-stretch:85%]">
          {title}
        </h1>
        <p className="mt-2 text-sm text-pretty text-ink-muted">{intro}</p>
      </div>
      <div aria-hidden className="border-t-2 border-dashed border-rule" />
      <div className="px-6 pt-6 pb-7 sm:px-8">{children}</div>
    </section>
  )
}
