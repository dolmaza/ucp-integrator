import { Link } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { navAreas } from './navigation'

export function NavList() {
  const { t } = useTranslation()

  return (
    <ul className="flex flex-col gap-0.5">
      {navAreas.map((area) => {
        const Icon = area.icon
        const label = t(`nav.areas.${area.key}`)
        const icon = <Icon aria-hidden className="size-[1.125rem] shrink-0" strokeWidth={1.75} />

        return (
          <li key={area.key}>
            {'to' in area ? (
              <Link
                to={area.to}
                className="flex min-h-11 items-center gap-3 px-5 text-sm font-semibold text-navy-200 transition-colors duration-150 hover:bg-navy-800 hover:text-white"
                activeProps={{ className: '!bg-paper !text-navy-900', 'aria-current': 'page' }}
                // An agent's record keeps Agents lit; only Overview's "/" must match exactly.
                activeOptions={{ exact: area.to === '/' }}
              >
                {icon}
                {label}
              </Link>
            ) : (
              <span className="flex min-h-11 items-center gap-3 px-5 text-sm text-navy-300">
                {icon}
                <span className="flex-1">{label}</span>
                <span aria-hidden className="text-xs tabular-nums">
                  {t('nav.phase', { phase: area.phase })}
                </span>
                <span className="sr-only">{t('nav.arrivesIn', { phase: area.phase })}</span>
              </span>
            )}
          </li>
        )
      })}
    </ul>
  )
}
