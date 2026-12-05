import { Outlet, useRouterState } from '@tanstack/react-router'
import { useTranslation } from 'react-i18next'
import { LanguageSwitch } from '@/components/LanguageSwitch'
import { Wordmark } from '@/components/Wordmark'
import type { AdminProfile } from '@/features/auth'
import { MobileNav } from './MobileNav'
import { navAreas } from './navigation'
import { NavList } from './NavList'
import { UserMenu } from './UserMenu'

export function AppShell({ admin }: { admin: AdminProfile }) {
  const { t } = useTranslation()
  const pathname = useRouterState({ select: (s) => s.location.pathname })
  const area = navAreas.find(
    (a) => 'to' in a && (a.to === pathname || (a.to !== '/' && pathname.startsWith(`${a.to}/`))),
  )

  return (
    <div className="min-h-dvh lg:grid lg:grid-cols-[15.5rem_1fr]">
      <aside className="on-navy hidden bg-navy-900 text-white lg:sticky lg:top-0 lg:flex lg:h-dvh lg:flex-col">
        <div className="px-5 pt-6 pb-7">
          <Wordmark className="text-xl" />
        </div>
        <nav aria-label={t('nav.label')} className="flex-1 overflow-y-auto">
          <NavList />
        </nav>
        <p className="border-t border-navy-700 px-5 py-4 font-mono text-xs text-navy-300">{t('app.protocol')}</p>
      </aside>

      <div className="flex min-w-0 flex-col">
        <header className="on-navy sticky top-0 z-10 flex h-14 items-center justify-between gap-3 bg-navy-900 px-2 lg:[&_:focus-visible]:outline-navy-900 lg:h-16 lg:border-b lg:border-rule lg:bg-paper lg:px-8">
          <div className="flex items-center gap-1 lg:hidden">
            <MobileNav />
            <Wordmark className="text-base text-white" />
          </div>
          {area && <p className="hidden text-sm font-semibold text-ink-muted lg:block">{t(`nav.areas.${area.key}`)}</p>}
          <div className="ml-auto flex items-center gap-3 lg:gap-5">
            <div className="hidden sm:block lg:hidden">
              <LanguageSwitch inverse />
            </div>
            <div className="hidden lg:block">
              <LanguageSwitch />
            </div>
            <UserMenu admin={admin} />
          </div>
        </header>
        <main className="flex-1 px-4 py-6 sm:px-6 lg:px-8 lg:py-8">
          <Outlet />
        </main>
      </div>
    </div>
  )
}
