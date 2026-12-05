import { Check, Copy } from 'lucide-react'
import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import type { ClientCredentials } from '../api/identityApi'

/** The one time a client's credentials leave the gateway: its id and, for a confidential client, its secret. */
export function SecretSlip({ issued, onDone }: { issued: ClientCredentials; onDone: () => void }) {
  const { t } = useTranslation()
  const heading = useRef<HTMLHeadingElement>(null)
  const [copied, setCopied] = useState<string | null>(null)

  useEffect(() => heading.current?.focus(), [])

  const copy = async (label: string, value: string) => {
    try {
      await navigator.clipboard.writeText(value)
      setCopied(label)
    } catch {
      setCopied(null)
    }
  }

  const lines = [
    { label: 'id', title: t('identity.clients.slip.clientId'), value: compact(issued.client.id) },
    ...(issued.secret ? [{ label: 'secret', title: t('identity.clients.slip.secret'), value: issued.secret }] : []),
  ]

  return (
    <div className="on-navy border-b-2 border-dashed border-navy-700 bg-navy-900 px-5 py-5 text-white sm:px-6">
      <h3 ref={heading} tabIndex={-1} className="text-base font-bold outline-none">
        {t('identity.clients.slip.title', { name: issued.client.name })}
      </h3>
      <p className="mt-1 max-w-[70ch] text-sm text-pretty text-navy-200">
        {t(issued.secret ? 'identity.clients.slip.once' : 'identity.clients.slip.public')}
      </p>
      <dl className="mt-4 flex flex-col gap-3">
        {lines.map((line) => (
          <div key={line.label} className="flex flex-col gap-1.5">
            <dt className="text-sm font-semibold">{line.title}</dt>
            <dd className="flex flex-wrap items-stretch gap-2">
              <output className="min-w-0 flex-1 basis-80 border border-navy-700 bg-navy-950 px-3 py-2.5 font-mono text-sm break-all select-all">
                {line.value}
              </output>
              <button
                type="button"
                aria-label={`${t('identity.clients.slip.copy')}: ${line.title}`}
                onClick={() => void copy(line.label, line.value)}
                className="inline-flex min-h-11 items-center gap-2 border border-white px-4 text-sm font-semibold transition-colors duration-150 hover:bg-navy-800"
              >
                {copied === line.label ? (
                  <Check aria-hidden className="size-4" strokeWidth={2} />
                ) : (
                  <Copy aria-hidden className="size-4" strokeWidth={2} />
                )}
                {copied === line.label ? t('identity.clients.slip.copied') : t('identity.clients.slip.copy')}
              </button>
            </dd>
          </div>
        ))}
      </dl>
      <button
        type="button"
        onClick={onDone}
        className="mt-5 inline-flex min-h-11 items-center bg-white px-5 text-sm font-semibold text-navy-900 transition-colors duration-150 hover:bg-navy-200"
      >
        {t('identity.clients.slip.done')}
      </button>
    </div>
  )
}

/** The client_id agents send: the id without dashes. */
export const compact = (id: string) => id.replaceAll('-', '')
