import type { StoreSettings, StoreSettingsInput } from '../api/storeApi'

export type SettingsDraft = Omit<StoreSettingsInput, 'storefrontUrl' | 'termsUrl' | 'privacyUrl'> & {
  storefrontUrl: string
  termsUrl: string
  privacyUrl: string
}

export type ProfileField = 'name' | 'currency' | 'storefrontUrl' | 'termsUrl' | 'privacyUrl'
export type ProfileProblem = 'nameRequired' | 'currency' | 'url'

export const toSettingsDraft = (settings: StoreSettings): SettingsDraft => ({
  ...settings,
  storefrontUrl: settings.storefrontUrl ?? '',
  termsUrl: settings.termsUrl ?? '',
  privacyUrl: settings.privacyUrl ?? '',
})

export const toSettingsInput = (draft: SettingsDraft): StoreSettingsInput => ({
  ...draft,
  name: draft.name.trim(),
  currency: draft.currency.trim().toUpperCase(),
  storefrontUrl: draft.storefrontUrl.trim() || null,
  termsUrl: draft.termsUrl.trim() || null,
  privacyUrl: draft.privacyUrl.trim() || null,
})

function isWebAddress(text: string) {
  try {
    const url = new URL(text)
    return (url.protocol === 'https:' || url.protocol === 'http:') && !url.username && !url.password
  } catch {
    return false
  }
}

export function checkProfile(draft: SettingsDraft): Partial<Record<ProfileField, ProfileProblem>> {
  const problems: Partial<Record<ProfileField, ProfileProblem>> = {}
  const name = draft.name.trim()
  if (!name || name.length > 100) problems.name = 'nameRequired'
  if (!/^[A-Za-z]{3}$/.test(draft.currency.trim())) problems.currency = 'currency'
  for (const field of ['storefrontUrl', 'termsUrl', 'privacyUrl'] as const) {
    const value = draft[field].trim()
    if (value && (value.length > 2048 || !isWebAddress(value))) problems[field] = 'url'
  }
  return problems
}

export const settingsChanged = (draft: SettingsDraft, saved: StoreSettings) =>
  JSON.stringify(toSettingsInput(draft)) !== JSON.stringify(toSettingsInput(toSettingsDraft(saved)))
