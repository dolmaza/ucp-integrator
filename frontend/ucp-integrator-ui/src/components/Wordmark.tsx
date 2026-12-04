import { useTranslation } from 'react-i18next'

/** The border-post mark: two posts and a raised barrier, beside the product name. */
export function Wordmark({ className = '' }: { className?: string }) {
  const { t } = useTranslation()
  return (
    <span className={`inline-flex items-center gap-2.5 font-extrabold tracking-tight [font-stretch:85%] ${className}`}>
      <svg
        aria-hidden
        viewBox="0 0 28 28"
        className="size-7 shrink-0"
        fill="none"
        stroke="currentColor"
        strokeWidth="2.25"
      >
        <path d="M5 25V9M23 25V9" strokeLinecap="square" />
        <path d="M5 13 24 5.5" strokeLinecap="square" />
        <path d="M2 25h24" strokeLinecap="square" />
      </svg>
      {t('app.name')}
    </span>
  )
}
