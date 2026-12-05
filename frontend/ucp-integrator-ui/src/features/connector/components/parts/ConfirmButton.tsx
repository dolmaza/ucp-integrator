import { useState, type ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@/components/Button'

type ConfirmButtonProps = {
  label: string
  /** The question shown in place of the button, naming exactly what will happen. */
  question: string
  confirmLabel: string
  onConfirm: () => void
  disabled?: boolean
  variant?: 'primary' | 'secondary' | 'quiet'
  /** `danger` confirms in the refused ink: for what cannot be undone (discard, delete, remove). */
  tone?: 'default' | 'danger'
  /** What the action will change, shown under the question while it is asked. */
  detail?: ReactNode
  className?: string
}

/** A consequential action asks once, in place: no dialog, and nothing happens until it is confirmed. */
export function ConfirmButton({
  label,
  question,
  confirmLabel,
  onConfirm,
  disabled,
  variant = 'secondary',
  tone = 'default',
  detail,
  className = '',
}: ConfirmButtonProps) {
  const { t } = useTranslation()
  const [asking, setAsking] = useState(false)

  if (!asking) {
    return (
      <Button variant={variant} disabled={disabled} className={className} onClick={() => setAsking(true)}>
        {label}
      </Button>
    )
  }

  const buttons = (
    <div className="flex flex-wrap items-center">
      <Button
        variant={tone === 'danger' ? 'danger' : 'primary'}
        onClick={() => {
          setAsking(false)
          onConfirm()
        }}
      >
        {confirmLabel}
      </Button>
      <Button variant="quiet" onClick={() => setAsking(false)}>
        {t('connector.common.cancel')}
      </Button>
    </div>
  )

  if (!detail) {
    return (
      <div
        role="group"
        aria-label={question}
        // An outline, not a border: the band stays the 44px height of the button it replaced.
        className={`flex min-h-11 flex-wrap items-center gap-x-3 bg-paper pl-4 outline -outline-offset-1 ${tone === 'danger' ? 'outline-refused' : 'outline-navy-900'} ${className}`}
      >
        <span className="py-2.5 text-sm font-semibold text-pretty">{question}</span>
        {buttons}
      </div>
    )
  }

  return (
    <div
      role="group"
      aria-label={question}
      className={`flex w-full max-w-2xl flex-col gap-3 border border-navy-900 bg-paper px-4 pt-3.5 pb-2 ${className}`}
    >
      <p className="text-sm font-semibold text-pretty">{question}</p>
      <div className="text-sm">{detail}</div>
      {buttons}
    </div>
  )
}
