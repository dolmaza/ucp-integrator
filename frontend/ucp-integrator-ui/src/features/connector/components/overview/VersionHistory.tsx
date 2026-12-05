import { Link } from '@tanstack/react-router'
import { Fragment, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@/components/Button'
import { Sheet } from '@/components/Sheet'
import { useWorkspace } from '../workspace'
import { VersionDiff } from './VersionDiff'

/**
 * Every version, newest first, with what it was based on; any version can be compared with the one
 * it came from, and the comparison opens under its row. On phones each row stacks into a short entry.
 */
export function VersionHistory() {
  const { t, i18n } = useTranslation()
  const { connector, version: open, search } = useWorkspace()
  const [compare, setCompare] = useState<{ from: number; to: number } | null>(null)
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })
  const when = (value: string | null) => (value ? dates.format(new Date(value)) : '—')

  return (
    <Sheet title={t('connector.versions.title')} intro={t('connector.versions.intro')}>
      <table className="w-full border-collapse text-sm">
        <thead className="sr-only md:not-sr-only">
          <tr className="border-b border-rule-soft text-left text-xs text-ink-muted">
            <th scope="col" className="w-24 px-5 py-2.5 font-semibold sm:px-6">
              {t('connector.versions.version')}
            </th>
            <th scope="col" className="px-2 py-2.5 font-semibold">
              {t('connector.versions.state')}
            </th>
            <th scope="col" className="px-2 py-2.5 font-semibold">
              {t('connector.versions.tested')}
            </th>
            <th scope="col" className="px-2 py-2.5 font-semibold">
              {t('connector.versions.published')}
            </th>
            <th scope="col" className="px-5 py-2.5 text-right font-semibold sm:px-6">
              <span className="sr-only">{t('connector.versions.actions')}</span>
            </th>
          </tr>
        </thead>
        <tbody className="[&>tr:last-child]:border-b-0">
          {connector.versions.map((v) => {
            const previous = v.basedOn ?? connector.versions.find((other) => other.number < v.number)?.number ?? null
            const comparing = compare?.to === v.number
            return (
              <Fragment key={v.number}>
                <tr
                  className={`grid grid-cols-[3.5rem_minmax(0,1fr)] gap-x-3 border-b border-rule-soft px-5 py-2 sm:px-6 md:table-row md:p-0 ${
                    v.number === open.number || comparing ? 'bg-paper' : ''
                  }`}
                >
                  <th scope="row" className="row-span-4 text-left font-mono font-semibold tabular-nums md:px-6 md:py-1">
                    <Link
                      to="/connector"
                      search={{ ...search, version: v.number }}
                      aria-current={v.number === open.number ? 'true' : undefined}
                      className="inline-flex min-h-11 min-w-11 items-center underline decoration-rule hover:decoration-ink"
                    >
                      v{v.number}
                    </Link>
                  </th>
                  <td className="pt-3 md:px-2 md:py-3">
                    <span className={v.isActive ? 'font-semibold text-cleared' : ''}>
                      {t(`connector.stamps.${v.isActive ? 'live' : v.status}`)}
                    </span>
                    {v.basedOn !== null && (
                      <span className="block text-xs text-ink-muted">
                        {t('connector.versions.from', { number: v.basedOn })}
                      </span>
                    )}
                  </td>
                  <td className="pt-1 text-xs text-ink-muted tabular-nums md:px-2 md:py-3 md:text-sm">
                    <span aria-hidden className="md:hidden">
                      {t('connector.versions.tested')}:{' '}
                    </span>
                    {when(v.testedAt)}
                  </td>
                  <td className="text-xs text-ink-muted tabular-nums md:px-2 md:py-3 md:text-sm">
                    <span aria-hidden className="md:hidden">
                      {t('connector.versions.published')}:{' '}
                    </span>
                    {when(v.publishedAt)}
                  </td>
                  <td className="md:px-6 md:py-1 md:text-right">
                    {previous !== null && (
                      <Button
                        variant="quiet"
                        aria-pressed={comparing}
                        aria-expanded={comparing}
                        className="-ml-5 aria-pressed:font-bold aria-pressed:decoration-ink md:-mr-5 md:ml-0"
                        onClick={() => setCompare(comparing ? null : { from: previous, to: v.number })}
                      >
                        {t('connector.versions.compare', { from: previous, to: v.number })}
                      </Button>
                    )}
                  </td>
                </tr>
                {comparing && (
                  <tr className="block border-b border-rule-soft bg-paper md:table-row">
                    <td colSpan={5} className="block md:table-cell">
                      <VersionDiff from={compare.from} to={compare.to} />
                    </td>
                  </tr>
                )}
              </Fragment>
            )
          })}
        </tbody>
      </table>
    </Sheet>
  )
}
