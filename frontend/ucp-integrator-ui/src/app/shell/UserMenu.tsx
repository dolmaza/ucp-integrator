import { Link } from '@tanstack/react-router'
import { ChevronDown, KeyRound, LogOut, ShieldCheck } from 'lucide-react'
import { useRef } from 'react'
import { useTranslation } from 'react-i18next'
import { useSignOutAndLeave, type AdminProfile } from '@/features/auth'

export function UserMenu({ admin }: { admin: AdminProfile }) {
  const { t } = useTranslation()
  const menu = useRef<HTMLDivElement>(null)
  const { signOut, isSigningOut } = useSignOutAndLeave()
  const roles = admin.roles.map((role) => t(`roles.${role}`, { defaultValue: role })).join(', ')
  const close = () => menu.current?.hidePopover()

  return (
    <>
      <button
        type="button"
        popoverTarget="account-menu"
        className="flex min-h-11 items-center gap-2.5 pr-1 pl-1 text-left text-white lg:text-ink"
      >
        <span aria-hidden className="grid size-8 place-items-center bg-navy-700 text-sm font-bold text-white uppercase">
          {admin.email.charAt(0)}
        </span>
        {/* No aria-label: the name is the visible text, prefixed (WCAG 2.5.3); below md it is read, not shown. */}
        <span className="sr-only">{t('account.menu')}: </span>
        <span className="sr-only flex-col leading-tight md:not-sr-only md:flex">
          <span className="text-sm font-semibold">{admin.email}</span>
          <span className="text-xs text-navy-300 lg:text-ink-muted">{roles}</span>
        </span>
        <ChevronDown aria-hidden className="size-4" strokeWidth={2} />
      </button>
      <div
        ref={menu}
        id="account-menu"
        popover="auto"
        className="fixed inset-auto top-15 right-3 m-0 w-72 border border-rule bg-sheet p-0 text-ink shadow-[0_12px_32px_-8px_rgb(20_31_58/0.28)] lg:top-16 lg:right-6"
      >
        <div className="border-b border-rule px-4 py-3.5">
          <p className="truncate text-sm font-semibold">{admin.email}</p>
          <p className="text-xs text-ink-muted">{roles}</p>
        </div>
        <ul className="py-1.5">
          <li>
            <Link
              to="/change-password"
              onClick={close}
              className="flex min-h-11 items-center gap-3 px-4 text-sm hover:bg-paper"
            >
              <KeyRound aria-hidden className="size-4" strokeWidth={1.75} />
              {t('account.changePassword')}
            </Link>
          </li>
          <li>
            <Link
              to="/two-step"
              onClick={close}
              className="flex min-h-11 items-center gap-3 px-4 text-sm hover:bg-paper"
            >
              <ShieldCheck aria-hidden className="size-4" strokeWidth={1.75} />
              <span className="flex-1">{t('account.twoStep')}</span>
              {admin.twoFactorEnabled && <span className="text-xs text-ink-muted">{t('auth.twoStep.onStamp')}</span>}
            </Link>
          </li>
          <li>
            <button
              type="button"
              onClick={signOut}
              disabled={isSigningOut}
              className="flex min-h-11 w-full items-center gap-3 px-4 text-sm hover:bg-paper disabled:text-ink-muted"
            >
              <LogOut aria-hidden className="size-4" strokeWidth={1.75} />
              {t('account.signOut')}
            </button>
          </li>
        </ul>
      </div>
    </>
  )
}
