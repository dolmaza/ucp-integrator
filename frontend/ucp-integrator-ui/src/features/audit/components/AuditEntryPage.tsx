import { Link } from '@tanstack/react-router'
import { ArrowLeft } from 'lucide-react'
import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { ConfirmButton } from '@/components/ConfirmButton'
import { Sheet } from '@/components/Sheet'
import { useCurrentAdmin } from '@/features/auth'
import type { AuditEntry } from '../api/auditApi'
import { useAuditEntry, useRevealAuditEntry } from '../api/auditQueries'
import { auditErrorKey, canReveal, hostOf, pretty } from '../model/audit'
import { OutcomeStamp } from './OutcomeStamp'

export function AuditEntryPage({ entryId }: { entryId: string }) {
  const { t } = useTranslation()
  const entry = useAuditEntry(entryId)

  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-8">
      <Link
        to="/audit"
        activeOptions={{ exact: true }}
        className="inline-flex min-h-11 items-center gap-2 self-start text-sm font-semibold underline decoration-rule underline-offset-4 hover:decoration-ink"
      >
        <ArrowLeft aria-hidden className="size-4" strokeWidth={2} />
        {t('audit.entry.back')}
      </Link>
      {entry.isPending ? (
        <p role="status" className="text-sm text-ink-muted">
          {t('audit.loading')}
        </p>
      ) : entry.isError ? (
        <Alert>{t(auditErrorKey(entry.error))}</Alert>
      ) : (
        <EntryRecord record={entry.data} />
      )}
    </div>
  )
}

function EntryRecord({ record }: { record: AuditEntry }) {
  const { t, i18n } = useTranslation()
  const admin = useCurrentAdmin()
  const reveal = useRevealAuditEntry(record.entry.id)
  const { entry } = record
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'medium' })
  const numbers = new Intl.NumberFormat(i18n.language)
  const revealed = reveal.data
  const mayReveal = canReveal(admin.data?.roles ?? []) && record.revealable

  const facts: [string, ReactNode][] = [
    ['when', <span className="tabular-nums">{dates.format(new Date(entry.occurredAt))}</span>],
    ['requestId', <span className="font-mono text-xs break-all">{entry.requestId}</span>],
    [
      'agent',
      entry.agentProfileUrl ? (
        <span className="break-all">
          {entry.agentName ?? hostOf(entry.agentProfileUrl)}
          <span className="block font-mono text-xs text-ink-muted">{entry.agentProfileUrl}</span>
        </span>
      ) : (
        t('audit.noAgent')
      ),
    ],
    ['transport', t(`audit.transports.${entry.transport}`, { defaultValue: entry.transport })],
    ['buyer', t(entry.buyerLinked ? 'audit.entry.buyerLinked' : 'audit.entry.buyerGuest')],
    ['status', <span className="tabular-nums">HTTP {entry.statusCode}</span>],
    ['duration', <span className="tabular-nums">{t('audit.ms', { value: numbers.format(entry.durationMs) })}</span>],
  ]
  if (entry.errorCode) facts.push(['errorCode', <span className="font-mono text-xs break-all">{entry.errorCode}</span>])
  if (entry.resourceId)
    facts.push([
      'resource',
      <span className="break-all">
        <span className="font-mono text-xs">{entry.resourceId}</span>
        {entry.resourceStatus && <span className="ml-2 text-ink-muted">{entry.resourceStatus}</span>}
      </span>,
    ])

  return (
    <>
      <header className="flex flex-col gap-3">
        <div className="flex flex-wrap items-center gap-x-5 gap-y-3">
          <h1 className="min-w-0 font-mono text-2xl font-bold break-all">{entry.operation}</h1>
          <OutcomeStamp outcome={entry.outcome} />
        </div>
        <p className="max-w-[70ch] text-sm text-pretty text-ink-muted">
          {t(`audit.entry.meaning.${entry.outcome}`, { defaultValue: '' })}
        </p>
        {mayReveal && !revealed && (
          <div className="flex flex-col gap-3 pt-1">
            {reveal.isError && <Alert>{t(auditErrorKey(reveal.error))}</Alert>}
            <ConfirmButton
              className="self-start"
              label={reveal.isPending ? t('audit.reveal.revealing') : t('audit.reveal.action')}
              disabled={reveal.isPending}
              question={t('audit.reveal.question')}
              confirmLabel={t('audit.reveal.confirm')}
              detail={t('audit.reveal.detail')}
              onConfirm={() => reveal.mutate()}
            />
          </div>
        )}
      </header>

      <Sheet title={t('audit.entry.call')}>
        <dl className="grid sm:grid-cols-[12rem_minmax(0,1fr)]">
          {facts.map(([key, value]) => (
            <div key={key} className="contents">
              <dt className="border-rule-soft px-5 pt-3 sm:border-b text-sm text-ink-muted sm:px-6 sm:py-3">
                {t(`audit.entry.facts.${key}`)}
              </dt>
              <dd className="border-b border-rule-soft px-5 pt-0.5 pb-3 text-sm sm:px-6 sm:py-3">{value}</dd>
            </div>
          ))}
        </dl>
      </Sheet>

      {revealed && (
        <p role="status" className="border border-navy-900 bg-sheet px-4 py-3 text-sm text-pretty">
          {t('audit.reveal.shown', { when: dates.format(new Date(revealed.revealedAt)) })}
        </p>
      )}

      <Payload
        title={t(revealed ? 'audit.entry.requestFull' : 'audit.entry.request')}
        body={revealed ? revealed.request : record.requestMasked}
      />
      <Payload
        title={t(revealed ? 'audit.entry.responseFull' : 'audit.entry.response')}
        body={revealed ? revealed.response : record.responseMasked}
      />
      {record.truncated && <p className="text-sm text-pretty text-ink-muted">{t('audit.entry.truncated')}</p>}

      <Sheet title={t('audit.entry.reveals')} intro={t('audit.entry.revealsIntro')}>
        {record.reveals.length === 0 ? (
          <p className="px-5 py-4 text-sm text-ink-muted sm:px-6">{t('audit.entry.noReveals')}</p>
        ) : (
          <ul className="flex flex-col">
            {record.reveals.map((r) => (
              <li
                key={`${r.adminEmail}-${r.revealedAt}`}
                className="flex flex-wrap justify-between gap-x-4 gap-y-1 border-b border-rule-soft px-5 py-3 text-sm last:border-b-0 sm:px-6"
              >
                <span className="break-all">{r.adminEmail}</span>
                <span className="text-ink-muted tabular-nums">{dates.format(new Date(r.revealedAt))}</span>
              </li>
            ))}
          </ul>
        )}
      </Sheet>
    </>
  )
}

function Payload({ title, body }: { title: string; body: string | null }) {
  const { t } = useTranslation()
  const text = pretty(body)

  return (
    <Sheet title={title}>
      {text === null ? (
        <p className="px-5 py-4 text-sm text-ink-muted sm:px-6">{t('audit.entry.noPayload')}</p>
      ) : (
        // Wrapped rather than scrolled, so a phone reads the whole payload without a scroll box inside the page.
        <pre className="bg-paper px-5 py-4 font-mono text-xs leading-relaxed [overflow-wrap:anywhere] whitespace-pre-wrap sm:px-6">
          {text}
        </pre>
      )}
    </Sheet>
  )
}
