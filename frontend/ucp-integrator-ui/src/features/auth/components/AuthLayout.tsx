import type { ReactNode } from 'react'
import { useTranslation } from 'react-i18next'
import { LanguageSwitch } from '@/components/LanguageSwitch'
import { Wordmark } from '@/components/Wordmark'

export function AuthLayout({ children }: { children: ReactNode }) {
  const { t } = useTranslation()

  return (
    <div className="grid min-h-dvh grid-rows-[auto_1fr] lg:grid-cols-[minmax(22rem,5fr)_7fr] lg:grid-rows-1">
      <header className="on-navy flex items-center justify-between gap-4 bg-navy-900 px-5 py-3 text-white lg:flex-col lg:items-start lg:justify-between lg:px-12 lg:py-12">
        <Wordmark className="text-xl lg:text-2xl" />
        <div className="hidden lg:block">
          <p className="max-w-[16ch] text-2xl leading-snug font-bold text-balance [font-stretch:85%]">
            {t('app.tagline')}
          </p>
          <p className="mt-3 font-mono text-sm text-navy-300">{t('app.protocol')}</p>
        </div>
        <div className="lg:hidden">
          <LanguageSwitch inverse />
        </div>
      </header>
      <main className="flex flex-col px-4 py-8 sm:px-8 lg:px-12">
        <div className="hidden justify-end lg:flex">
          <LanguageSwitch />
        </div>
        <div className="flex flex-1 items-start justify-center sm:items-center">{children}</div>
      </main>
    </div>
  )
}
