import { Link } from '@tanstack/react-router'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Button } from '@/components/Button'
import { Sheet } from '../parts/Sheet'
import { useWorkspace } from '../workspace'
import { VersionDiff } from './VersionDiff'

/** Every version, newest first, with what it was based on; any two neighbours can be compared. */
export function VersionHistory() {
  const { t, i18n } = useTranslation()
  const { connector, version: open, search } = useWorkspace()
  const [compare, setCompare] = useState<{ from: number; to: number } | null>(null)
  const dates = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short' })
  const when = (value: string | null) => (value ? dates.format(new Date(value)) : '—')

  return (
    <Sheet title={t('connector.versions.title')} intro={t('connector.versions.intro')}>
      <div className="relative overflow-x-auto">
        <table className="w-full min-w-[40rem] border-collapse text-sm">
          <thead>
            <tr className="border-b border-rule-soft text-left text-xs text-ink-muted">
              <th scope="col" className="px-5 py-2.5 font-semibold sm:px-6">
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
          <tbody>
            {connector.versions.map((v) => {
              const previous = v.basedOn ?? connector.versions.find((other) => other.number < v.number)?.number ?? null
              return (
                <tr
                  key={v.number}
                  className={`border-b border-rule-soft last:border-0 ${v.number === open.number ? 'bg-paper' : ''}`}
                >
                  <th scope="row" className="px-5 py-3 text-left font-mono font-semibold tabular-nums sm:px-6">
                    <Link
                      to="/connector"
                      search={{ ...search, version: v.number }}
                      aria-current={v.number === open.number ? 'true' : undefined}
                      className="inline-flex min-h-11 items-center underline decoration-rule hover:decoration-ink"
                    >
                      v{v.number}
                    </Link>
                  </th>
                  <td className="px-2 py-3">
                    <span className={v.isActive ? 'font-semibold text-cleared' : ''}>
                      {t(`connector.stamps.${v.isActive ? 'live' : v.status}`)}
                    </span>
                    {v.basedOn !== null && (
                      <span className="block text-xs text-ink-muted">
                        {t('connector.versions.from', { number: v.basedOn })}
                      </span>
                    )}
                  </td>
                  <td className="px-2 py-3 text-ink-muted tabular-nums">{when(v.testedAt)}</td>
                  <td className="px-2 py-3 text-ink-muted tabular-nums">{when(v.publishedAt)}</td>
                  <td className="px-5 py-3 text-right sm:px-6">
                    {previous !== null && (
                      <Button
                        variant="quiet"
                        aria-pressed={compare?.to === v.number}
                        onClick={() => setCompare(compare?.to === v.number ? null : { from: previous, to: v.number })}
                      >
                        {t('connector.versions.compare', { from: previous, to: v.number })}
                      </Button>
                    )}
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      {compare && (
        <>
          <div aria-hidden className="border-t-2 border-dashed border-rule" />
          <VersionDiff from={compare.from} to={compare.to} />
        </>
      )}
    </Sheet>
  )
}
