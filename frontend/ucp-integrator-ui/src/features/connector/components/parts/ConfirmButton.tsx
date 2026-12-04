import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@/components/Button'

type ConfirmButtonProps = {
  label: string
  /** The question shown in place of the button, naming exactly what will happen. */
  question: string
  confirmLabel: string
  onConfirm: () => void
  disabled?: boolean
  variant?: 'primary' | 'secondary'
}

/** A consequential action asks once, in place: no dialog, and nothing happens until it is confirmed. */
export function ConfirmButton({
  label,
  question,
  confirmLabel,
  onConfirm,
  disabled,
  variant = 'secondary',
}: ConfirmButtonProps) {
  const { t } = useTranslation()
  const [asking, setAsking] = useState(false)

  if (!asking) {
    return (
      <Button variant={variant} disabled={disabled} onClick={() => setAsking(true)}>
        {label}
      </Button>
    )
  }

  return (
    <div
      role="group"
      aria-label={question}
      className="flex flex-wrap items-center gap-2 border border-navy-900 bg-paper py-1 pr-1 pl-3"
    >
      <span className="text-sm font-semibold">{question}</span>
      <Button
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
}
