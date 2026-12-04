import { useRouterState } from '@tanstack/react-router'
import { Menu, X } from 'lucide-react'
import { useEffect, useRef } from 'react'
import { useTranslation } from 'react-i18next'
import { LanguageSwitch } from '@/components/LanguageSwitch'
import { Wordmark } from '@/components/Wordmark'
import { NavList } from './NavList'

export function MobileNav() {
  const { t } = useTranslation()
  const dialog = useRef<HTMLDialogElement>(null)
  const pathname = useRouterState({ select: (s) => s.location.pathname })

  useEffect(() => dialog.current?.close(), [pathname])

  return (
    <>
      <button
        type="button"
        onClick={() => dialog.current?.showModal()}
        aria-label={t('nav.openMenu')}
        className="grid size-11 place-items-center text-white lg:hidden"
      >
        <Menu aria-hidden className="size-6" strokeWidth={1.75} />
      </button>
      {/* Backdrop click is a pointer shortcut; keyboard users close with Esc (native to dialog) or the button. */}
      {/* eslint-disable-next-line jsx-a11y/click-events-have-key-events, jsx-a11y/no-noninteractive-element-interactions */}
      <dialog
        ref={dialog}
        aria-label={t('nav.label')}
        className="on-navy m-0 h-dvh max-h-none w-[min(20rem,86vw)] max-w-none animate-drawer bg-navy-900 text-white backdrop:bg-navy-950/60"
        onClick={(event) => event.target === dialog.current && dialog.current.close()}
      >
        <div className="flex items-center justify-between py-3 pr-2 pl-5">
          <Wordmark className="text-lg" />
          <button
            type="button"
            onClick={() => dialog.current?.close()}
            aria-label={t('nav.closeMenu')}
            className="grid size-11 place-items-center"
          >
            <X aria-hidden className="size-6" strokeWidth={1.75} />
          </button>
        </div>
        <nav aria-label={t('nav.label')} className="py-2">
          <NavList />
        </nav>
        <div className="border-t border-navy-700 px-5 py-4">
          <LanguageSwitch inverse />
        </div>
      </dialog>
    </>
  )
}
