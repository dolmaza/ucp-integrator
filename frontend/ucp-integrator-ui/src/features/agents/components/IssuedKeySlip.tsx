import { Check, Copy } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import type { IssuedApiKey } from '../api/agentsApi'

/**
 * The one time a key's secret exists outside the agent's hands: printed on a navy slip, with a copy
 * action, until the admin says they have stored it. Nothing can show it again.
 */
export function IssuedKeySlip({ issued, onDone }: { issued: IssuedApiKey; onDone: () => void }) {
  const { t } = useTranslation()
  const heading = useRef<HTMLHeadingElement>(null)
  const [copied, setCopied] = useState(false)

  useEffect(() => heading.current?.focus(), [])

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(issued.secret)
      setCopied(true)
    } catch {
      setCopied(false)
    }
  }

  return (
    <div className="on-navy border-b-2 border-dashed border-navy-700 bg-navy-900 px-5 py-5 text-white sm:px-6">
      <h3 ref={heading} tabIndex={-1} className="text-base font-bold outline-none">
        {t('agents.keys.slip.title', { label: issued.key.label || `ucpk_${issued.key.prefix}` })}
      </h3>
      <p className="mt-1 max-w-[70ch] text-sm text-pretty text-navy-200">{t('agents.keys.slip.once')}</p>
      <div className="mt-4 flex flex-wrap items-stretch gap-2">
        <output
          aria-label={t('agents.keys.slip.secret')}
          className="min-w-0 flex-1 basis-80 border border-navy-700 bg-navy-950 px-3 py-2.5 font-mono text-sm break-all select-all"
        >
          {issued.secret}
        </output>
        <button
          type="button"
          onClick={() => void copy()}
          className="inline-flex min-h-11 items-center gap-2 border border-white px-4 text-sm font-semibold transition-colors duration-150 hover:bg-navy-800"
        >
          {copied ? (
            <Check aria-hidden className="size-4" strokeWidth={2} />
          ) : (
            <Copy aria-hidden className="size-4" strokeWidth={2} />
          )}
          {copied ? t('agents.keys.slip.copied') : t('agents.keys.slip.copy')}
        </button>
      </div>
      <p className="mt-3 text-sm text-pretty text-navy-200">
        {t('agents.keys.slip.howTo')} <code className="font-mono text-white">X-API-Key</code>
      </p>
      <button
        type="button"
        onClick={onDone}
        className="mt-4 inline-flex min-h-11 items-center bg-white px-5 text-sm font-semibold text-navy-900 transition-colors duration-150 hover:bg-navy-200"
      >
        {t('agents.keys.slip.done')}
      </button>
    </div>
  )
}
