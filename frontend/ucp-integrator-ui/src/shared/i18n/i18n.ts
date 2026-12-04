import { createInstance } from 'i18next'
import { initReactI18next } from 'react-i18next'
import en from './locales/en.json'
import ka from './locales/ka.json'

export const supportedLocales = ['en', 'ka'] as const
export type Locale = (typeof supportedLocales)[number]

const storageKey = 'ucp-admin.locale'

function isLocale(value: unknown): value is Locale {
  return supportedLocales.includes(value as Locale)
}

function initialLocale(): Locale {
  const stored = globalThis.localStorage?.getItem(storageKey)
  return isLocale(stored) ? stored : 'en'
}

export const i18n = createInstance()

i18n.on('languageChanged', (lng) => {
  document.documentElement.lang = lng
  if (isLocale(lng)) globalThis.localStorage?.setItem(storageKey, lng)
})

void i18n.use(initReactI18next).init({
  resources: { en: { translation: en }, ka: { translation: ka } },
  lng: initialLocale(),
  fallbackLng: 'en',
  supportedLngs: supportedLocales,
  interpolation: { escapeValue: false },
})
