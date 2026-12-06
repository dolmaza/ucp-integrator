import { useTranslation } from 'react-i18next'
import { supportedLocales } from '@/shared/i18n/i18n'

const short = { en: 'EN', ka: 'ქა' } satisfies Record<(typeof supportedLocales)[number], string>

type LanguageSwitchProps = { inverse?: boolean }

export function LanguageSwitch({ inverse = false }: LanguageSwitchProps) {
  const { t, i18n } = useTranslation()
  const frame = inverse ? 'border-navy-300' : 'border-navy-900'
  const on = inverse ? 'bg-white text-navy-900' : 'bg-navy-900 text-white'
  const off = inverse ? 'text-navy-200 hover:text-white' : 'text-ink hover:bg-paper'

  return (
    <div role="group" aria-label={t('language.label')} className={`flex border ${frame}`}>
      {supportedLocales.map((locale) => {
        const active = i18n.resolvedLanguage === locale
        return (
          <button
            key={locale}
            type="button"
            lang={locale}
            aria-pressed={active}
            onClick={() => void i18n.changeLanguage(locale)}
            className={`min-h-11 min-w-11 px-2.5 text-sm font-bold transition-colors duration-150 ${active ? on : off}`}
          >
            {/* The name keeps the visible code first (WCAG 2.5.3), then the language in full. */}
            {short[locale]}
            <span className="sr-only"> {t(`language.${locale}`)}</span>
          </button>
        )
      })}
    </div>
  )
}
