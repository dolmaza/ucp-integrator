import { isApiError } from '@/shared/api/httpClient'

const known = [
  'StoreSettings.NameRequired',
  'StoreSettings.CurrencyInvalid',
  'StoreSettings.UrlInvalid',
  'StoreSettings.StaleRevision',
  'ShippingRules.CurrencyInvalid',
  'ShippingRules.TooManyRates',
  'ShippingRules.IdInvalid',
  'ShippingRules.DuplicateId',
  'ShippingRules.TextInvalid',
  'ShippingRules.AmountInvalid',
  'ShippingRules.StaleRevision',
] as const

/** The i18n key that explains a failed save, from the API's error code. */
export function saveErrorKey(error: unknown): string {
  if (isApiError(error, 0)) return 'store.errors.network'
  if (isApiError(error, 403)) return 'store.errors.forbidden'
  if (isApiError(error) && error.code && (known as readonly string[]).includes(error.code)) {
    return `store.errors.${error.code.replace('.', '_')}`
  }
  return 'store.errors.unexpected'
}

/** Someone else saved first: the only recovery is to reload their version. */
export const isStale = (error: unknown) => isApiError(error, 409)

/** Mirrors the API's ManageIntegration policy: viewers and operators read these pages only. */
export const canManageStore = (roles: readonly string[]) => roles.includes('Admin') || roles.includes('Integrator')
