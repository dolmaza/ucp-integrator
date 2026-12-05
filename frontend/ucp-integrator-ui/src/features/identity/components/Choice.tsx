import type { ReactNode } from 'react'

export function Choices({ legend, disabled, children }: { legend: string; disabled: boolean; children: ReactNode }) {
  return (
    <fieldset className="flex flex-col gap-2" disabled={disabled}>
      <legend className="mb-1.5 text-sm font-semibold">{legend}</legend>
      <div className="grid gap-2 md:grid-cols-2">{children}</div>
    </fieldset>
  )
}

type ChoiceProps = { name: string; checked: boolean; onSelect: () => void; title: string; detail: string }

/** A radio card: the choice and, under it, what it does. */
export function Choice({ name, checked, onSelect, title, detail }: ChoiceProps) {
  return (
    <label
      className={`grid grid-cols-[auto_minmax(0,1fr)] items-start gap-x-3 gap-y-1 border px-4 py-3.5 transition-colors duration-150 ${
        checked ? 'border-navy-900 bg-paper' : 'border-rule'
      } has-enabled:cursor-pointer has-enabled:hover:border-navy-700`}
    >
      <input type="radio" name={name} checked={checked} onChange={onSelect} className="mt-1 size-4 shrink-0" />
      <span className="text-sm font-semibold">{title}</span>
      <span className="col-start-2 text-sm text-pretty text-ink-muted">{detail}</span>
    </label>
  )
}

export function Unit({ children }: { children: string }) {
  return <span className="flex items-center pr-3 text-sm whitespace-nowrap text-ink-muted">{children}</span>
}
