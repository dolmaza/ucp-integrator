import { Link, useNavigate } from '@tanstack/react-router'
import { Search, X } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { Button } from '@/components/Button'
import { SelectField } from '@/components/Fields'
import { PageHeading } from '@/components/PageHeading'
import { Sheet } from '@/components/Sheet'
import { operations, outcomes, transports, type AuditSearch } from '../api/auditApi'
import { useAuditPage } from '../api/auditQueries'
import { auditErrorKey, hostOf } from '../model/audit'
import { OutcomeStamp } from './OutcomeStamp'

/** The register of every agent call, newest first, searched by the identifiers a person has in hand. */
export function AuditPage({ search = {} }: { search?: AuditSearch }) {
  const { t } = useTranslation()
  const navigate = useNavigate()

  const refine = (next: AuditSearch) =>
    void navigate({ to: '.', search: Object.fromEntries(Object.entries(next).filter(([, v]) => v)), replace: true })

  return (
    <div className="mx-auto flex w-full max-w-5xl flex-col gap-8">
      <PageHeading title={t('audit.title')} lede={t('audit.lede')} />
      {/* Remount per search, so paging starts again from the newest. */}
      <Register key={JSON.stringify(search)} search={search} onRefine={refine} />
    </div>
  )
}

function Register({ search, onRefine }: { search: AuditSearch; onRefine: (next: AuditSearch) => void }) {
  const { t, i18n } = useTranslation()
  const [cursors, setCursors] = useState<string[]>([])
  const before = cursors.at(-1) ?? null
  const page = useAuditPage(search, before)
  const [text, setText] = useState(search.q ?? '')
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'medium' })
  const numbers = new Intl.NumberFormat(i18n.language)

  const submit = (event: FormEvent) => {
    event.preventDefault()
    onRefine({ ...search, q: text.trim() || undefined })
  }

  const outcomeFilters = ['all', ...outcomes] as const

  return (
    <Sheet title={t('audit.register.title')} intro={t('audit.register.intro')}>
      <div className="flex flex-col gap-4 border-b border-rule px-5 py-4 sm:px-6">
        <form role="search" onSubmit={submit} className="flex flex-col gap-1.5">
          <label htmlFor="audit-q" className="text-sm font-semibold">
            {t('audit.filters.q')}
          </label>
          <div className="flex min-w-0 gap-2">
            <input
              id="audit-q"
              type="search"
              value={text}
              onChange={(event) => setText(event.target.value)}
              spellCheck={false}
              autoComplete="off"
              aria-describedby="audit-q-hint"
              className="min-h-11 w-full min-w-0 border border-rule bg-sheet px-3 font-mono text-sm outline-none hover:border-navy-700 focus:border-navy-900"
            />
            <Button type="submit" variant="secondary">
              <Search aria-hidden className="size-4" strokeWidth={2} />
              {t('audit.filters.find')}
            </Button>
          </div>
          <p id="audit-q-hint" className="text-xs text-pretty text-ink-muted">
            {t('audit.filters.qHint')}
          </p>
        </form>
        <div className="grid gap-4 sm:grid-cols-2">
          <SelectField
            label={t('audit.filters.operation')}
            value={search.operation ?? ''}
            onChange={(event) => onRefine({ ...search, operation: event.target.value || undefined })}
            options={[
              { value: '', label: t('audit.filters.anyOperation') },
              ...operations.map((operation) => ({ value: operation, label: operation })),
            ]}
          />
          <SelectField
            label={t('audit.filters.transport')}
            value={search.transport ?? ''}
            onChange={(event) =>
              onRefine({ ...search, transport: (event.target.value || undefined) as AuditSearch['transport'] })
            }
            options={[
              { value: '', label: t('audit.filters.anyTransport') },
              ...transports.map((transport) => ({ value: transport, label: t(`audit.transports.${transport}`) })),
            ]}
          />
        </div>
        {search.agent && (
          <p className="flex flex-wrap items-center gap-x-2 text-sm">
            <span className="text-ink-muted">{t('audit.filters.agent')}</span>
            <span className="font-mono text-xs break-all">{hostOf(search.agent)}</span>
            <button
              type="button"
              onClick={() => onRefine({ ...search, agent: undefined })}
              className="inline-flex min-h-11 items-center gap-1 px-2 font-semibold underline decoration-rule underline-offset-4 hover:decoration-ink"
            >
              <X aria-hidden className="size-4" strokeWidth={2} />
              {t('audit.filters.clearAgent')}
            </button>
          </p>
        )}
      </div>
      <div
        role="group"
        aria-label={t('audit.filters.outcome')}
        className="flex flex-wrap gap-x-1 border-b border-rule px-3 py-1 sm:px-4"
      >
        {outcomeFilters.map((outcome) => (
          <button
            key={outcome}
            type="button"
            aria-pressed={(search.outcome ?? 'all') === outcome}
            onClick={() => onRefine({ ...search, outcome: outcome === 'all' ? undefined : outcome })}
            className="inline-flex min-h-11 items-center border-b-2 border-transparent px-2 text-sm text-ink-muted hover:text-ink aria-pressed:border-navy-900 aria-pressed:font-bold aria-pressed:text-ink"
          >
            {t(`audit.filters.outcomes.${outcome}`)}
          </button>
        ))}
      </div>

      {page.isPending ? (
        <p role="status" className="px-5 py-4 text-sm text-ink-muted sm:px-6">
          {t('audit.loading')}
        </p>
      ) : page.isError ? (
        <div className="px-5 py-4 sm:px-6">
          <Alert>{t(auditErrorKey(page.error))}</Alert>
        </div>
      ) : page.data.items.length === 0 ? (
        <p className="px-5 py-4 text-sm text-pretty text-ink-muted sm:px-6">
          {Object.values(search).some(Boolean) ? t('audit.register.emptyFiltered') : t('audit.register.empty')}
        </p>
      ) : (
        <div className={page.isPlaceholderData ? 'opacity-60 transition-opacity' : 'transition-opacity'}>
          <div
            aria-hidden
            className="caps hidden grid-cols-[minmax(0,1fr)_8rem_4rem_5rem_11rem] gap-x-4 border-b border-rule px-6 py-2 text-xs font-semibold tracking-[0.06em] text-ink-muted uppercase md:grid"
          >
            <span>{t('audit.columns.call')}</span>
            <span>{t('audit.columns.outcome')}</span>
            <span className="text-right">{t('audit.columns.status')}</span>
            <span className="text-right">{t('audit.columns.duration')}</span>
            <span className="text-right">{t('audit.columns.when')}</span>
          </div>
          <ul className="flex flex-col">
            {page.data.items.map((entry) => (
              <li
                key={entry.id}
                className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 gap-y-2 border-b border-rule-soft px-5 py-3 last:border-b-0 sm:px-6 md:grid-cols-[minmax(0,1fr)_8rem_4rem_5rem_11rem]"
              >
                <div className="min-w-0">
                  <Link
                    to="/audit/$entryId"
                    params={{ entryId: entry.id }}
                    className="inline-flex min-h-11 items-center font-mono text-sm font-semibold break-all underline decoration-rule underline-offset-4 hover:decoration-ink md:min-h-0"
                  >
                    {entry.operation}
                  </Link>
                  <p className="text-xs text-ink-muted">
                    {entry.agentName ?? (entry.agentProfileUrl ? hostOf(entry.agentProfileUrl) : t('audit.noAgent'))}
                    {' · '}
                    {t(`audit.transports.${entry.transport}`, { defaultValue: entry.transport })}
                    {entry.errorCode && (
                      <span className="block font-mono [overflow-wrap:anywhere]">{entry.errorCode}</span>
                    )}
                  </p>
                </div>
                <div>
                  <OutcomeStamp outcome={entry.outcome} />
                </div>
                <p className="col-span-2 flex flex-wrap gap-x-4 text-xs text-ink-muted tabular-nums md:contents md:text-sm md:text-ink">
                  <span className="md:text-right">
                    <span className="md:sr-only">{t('audit.columns.status')}: </span>
                    {entry.statusCode}
                  </span>
                  <span className="md:text-right">
                    <span className="md:sr-only">{t('audit.columns.duration')}: </span>
                    {t('audit.ms', { value: numbers.format(entry.durationMs) })}
                  </span>
                  <span className="md:text-right">
                    <span className="md:sr-only">{t('audit.columns.when')}: </span>
                    {dates.format(new Date(entry.occurredAt))}
                  </span>
                </p>
              </li>
            ))}
          </ul>
          {(cursors.length > 0 || page.data.nextCursor) && (
            <nav
              aria-label={t('audit.register.pages')}
              className="flex flex-wrap justify-end gap-2 border-t border-rule px-5 py-3 sm:px-6"
            >
              <Button variant="secondary" disabled={cursors.length === 0} onClick={() => setCursors([])}>
                {t('audit.register.newest')}
              </Button>
              <Button
                variant="secondary"
                disabled={!page.data.nextCursor}
                onClick={() => page.data.nextCursor && setCursors([...cursors, page.data.nextCursor])}
              >
                {t('audit.register.older')}
              </Button>
            </nav>
          )}
        </div>
      )}
    </Sheet>
  )
}
