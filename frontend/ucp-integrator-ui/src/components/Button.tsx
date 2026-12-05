import type { ButtonHTMLAttributes } from 'react'

type Variant = 'primary' | 'secondary' | 'quiet' | 'danger'

const variants = {
  primary: 'bg-navy-900 text-white hover:bg-navy-800 active:bg-navy-950 disabled:bg-navy-700 disabled:text-navy-200',
  secondary:
    'border border-navy-900 bg-sheet text-ink hover:bg-paper active:bg-rule-soft disabled:border-rule disabled:text-ink-muted',
  quiet: 'text-ink underline decoration-rule hover:decoration-ink disabled:text-ink-muted',
  /** Only for confirming something that cannot be undone: the refused ink is spent on the refusal. */
  danger: 'bg-refused text-white hover:bg-[#9a2019] active:bg-[#821b15] disabled:opacity-60',
} satisfies Record<Variant, string>

type ButtonProps = ButtonHTMLAttributes<HTMLButtonElement> & { variant?: Variant }

export function Button({ variant = 'primary', className = '', type = 'button', ...props }: ButtonProps) {
  return (
    <button
      type={type}
      className={`inline-flex min-h-11 items-center justify-center gap-2 px-5 text-sm font-semibold transition-colors duration-150 disabled:cursor-not-allowed ${variants[variant]} ${className}`}
      {...props}
    />
  )
}
