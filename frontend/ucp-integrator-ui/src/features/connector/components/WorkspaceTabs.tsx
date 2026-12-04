import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { connectorTabs, type ConnectorTab } from '../model/search'
import { useWorkspace } from './workspace'

/** The workspace's three sheets, as links: each tab is a URL, so it survives reloads and can be shared. */
export function WorkspaceTabs({ current }: { current: ConnectorTab }) {
  const { t } = useTranslation()
  const { search, version } = useWorkspace()
  const problemCount = version.problems.length

  return (
    <nav aria-label={t('connector.tabs.label')} className="relative -mb-6 overflow-x-auto">
      <ul className="flex min-w-max border-b border-rule">
        {connectorTabs.map((tab) => {
          const active = tab === current
          return (
            <li key={tab}>
              <Link
                to="/connector"
                search={{ ...search, tab }}
                aria-current={active ? 'page' : undefined}
                className={`-mb-px flex min-h-11 items-center gap-2 border px-4 text-sm font-semibold transition-colors duration-150 sm:px-5 ${
                  active
                    ? 'border-rule border-b-sheet bg-sheet text-ink'
                    : 'border-transparent text-ink-muted hover:text-ink'
                }`}
              >
                {t(`connector.tabs.${tab}`)}
                {tab === 'operations' && problemCount > 0 && (
                  <span className="bg-refused-wash px-1.5 text-xs text-refused tabular-nums">
                    {t('connector.tabs.problems', { count: problemCount })}
                  </span>
                )}
              </Link>
            </li>
          )
        })}
      </ul>
    </nav>
  )
}
