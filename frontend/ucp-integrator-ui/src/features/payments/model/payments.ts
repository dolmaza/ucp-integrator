import { isApiError } from '@/shared/api/httpClient'
import { toMajor, toMinor } from '@/features/store'
import type { PaymentPath, PaymentPathStatus, PaymentSettings, PaymentSettingsInput } from '../api/paymentsApi'

/** Console order: what needs nothing from the buyer's agent first, what needs the most last. */
export const paymentPaths: readonly PaymentPath[] = ['hostedPage', 'cashOnDelivery', 'walletToken', 'savedToken']

export type WalletDraft = { name: string; version: string; specUrl: string; schemaUrl: string; configJson: string }

/** The paths a store may choose to take only under an AP2 mandate; a saved card always needs one. */
export const mandateChoicePaths: readonly PaymentPath[] = ['hostedPage', 'cashOnDelivery', 'walletToken']

export type PaymentsDraft = {
  enabled: Record<PaymentPath, boolean>
  needsMandate: Record<PaymentPath, boolean>
  wallet: WalletDraft
  maxPerOrder: string
  maxPerDay: string
  categories: string
  acceptLiability: boolean
}

export type PaymentsProblem =
  | 'walletName'
  | 'walletVersion'
  | 'walletSpecUrl'
  | 'walletSchemaUrl'
  | 'walletConfig'
  | 'maxPerOrder'
  | 'maxPerDay'
  | 'liability'

/** Google Pay's UCP handler, the wallet most stores offer; every field stays editable. */
export const walletSuggestion: WalletDraft = {
  name: 'com.google.pay',
  version: '2026-01-11',
  specUrl: 'https://pay.google.com/gp/p/ucp/2026-01-11/',
  schemaUrl: 'https://pay.google.com/gp/p/ucp/2026-01-11/schemas/config.json',
  configJson: '{}',
}

export const maxCategories = 50

export const toDraft = (settings: PaymentSettings): PaymentsDraft => ({
  enabled: Object.fromEntries(paymentPaths.map((path) => [path, statusOf(settings, path).enabled])) as Record<
    PaymentPath,
    boolean
  >,
  needsMandate: Object.fromEntries(
    paymentPaths.map((path) => [path, statusOf(settings, path).requiresMandate]),
  ) as Record<PaymentPath, boolean>,
  wallet: settings.wallet ? { ...settings.wallet } : { ...walletSuggestion },
  maxPerOrder: settings.savedCard.maxPerOrderMinor > 0 ? toMajor(settings.savedCard.maxPerOrderMinor) : '',
  maxPerDay: settings.savedCard.maxPerDayMinor > 0 ? toMajor(settings.savedCard.maxPerDayMinor) : '',
  categories: settings.savedCard.categories.join(', '),
  acceptLiability: false,
})

export const statusOf = (settings: PaymentSettings, path: PaymentPath): PaymentPathStatus =>
  settings.paths.find((status) => status.path === path) ?? {
    path,
    enabled: false,
    supportedByConnector: false,
    advertised: false,
    handlerName: null,
    handlerId: null,
    requiresMandate: path === 'savedToken',
  }

export const categoriesOf = (text: string) => [
  ...new Set(
    text
      .split(',')
      .map((category) => category.trim())
      .filter(Boolean),
  ),
]

const reverseDomain = /^[a-z][a-z0-9-]*(\.[a-z0-9][a-z0-9-]*)+$/
const dateVersion = /^\d{4}-\d{2}-\d{2}$/

const isHttps = (text: string) => {
  try {
    return new URL(text.trim()).protocol === 'https:'
  } catch {
    return false
  }
}

const isJsonObject = (text: string) => {
  if (!text.trim()) return true
  try {
    const value: unknown = JSON.parse(text)
    return typeof value === 'object' && value !== null && !Array.isArray(value)
  } catch {
    return false
  }
}

export function checkDraft(draft: PaymentsDraft, saved: PaymentSettings): Partial<Record<PaymentsProblem, true>> {
  const problems: Partial<Record<PaymentsProblem, true>> = {}
  if (draft.enabled.walletToken) {
    if (!reverseDomain.test(draft.wallet.name.trim())) problems.walletName = true
    if (!dateVersion.test(draft.wallet.version.trim())) problems.walletVersion = true
    if (!isHttps(draft.wallet.specUrl)) problems.walletSpecUrl = true
    if (!isHttps(draft.wallet.schemaUrl)) problems.walletSchemaUrl = true
    if (!isJsonObject(draft.wallet.configJson)) problems.walletConfig = true
  }
  if (draft.enabled.savedToken) {
    const perOrder = toMinor(draft.maxPerOrder)
    const perDay = toMinor(draft.maxPerDay)
    if (!perOrder) problems.maxPerOrder = true
    if (!perDay || (perOrder !== null && perDay < perOrder)) problems.maxPerDay = true
    if (!saved.savedCard.liabilityAcceptedAt && !draft.acceptLiability) problems.liability = true
  }
  return problems
}

export const draftChanged = (draft: PaymentsDraft, saved: PaymentSettings) =>
  JSON.stringify(draft) !== JSON.stringify(toDraft(saved))

export const toInput = (draft: PaymentsDraft, revision: number): PaymentSettingsInput => ({
  revision,
  hostedPageEnabled: draft.enabled.hostedPage,
  cashOnDeliveryEnabled: draft.enabled.cashOnDelivery,
  walletEnabled: draft.enabled.walletToken,
  wallet: draft.enabled.walletToken
    ? {
        name: draft.wallet.name.trim(),
        version: draft.wallet.version.trim(),
        specUrl: draft.wallet.specUrl.trim(),
        schemaUrl: draft.wallet.schemaUrl.trim(),
        configJson: draft.wallet.configJson.trim() || '{}',
      }
    : null,
  savedCard: {
    enabled: draft.enabled.savedToken,
    maxPerOrderMinor: toMinor(draft.maxPerOrder) ?? 0,
    maxPerDayMinor: toMinor(draft.maxPerDay) ?? 0,
    categories: categoriesOf(draft.categories),
  },
  acceptLiability: draft.acceptLiability,
  mandatePaths: mandateChoicePaths.filter((path) => draft.needsMandate[path]),
})

export type PathState = 'advertised' | 'off' | 'unsupported' | 'notOffered'

/** What agents see of a path: the stamp beside it. */
export function pathState(status: PaymentPathStatus): PathState {
  if (!status.enabled) return 'off'
  if (!status.supportedByConnector) return 'unsupported'
  return status.advertised ? 'advertised' : 'notOffered'
}

/** Mirrors the API's ManagePayments policy: only admins decide how buyers pay. */
export const canManagePayments = (roles: readonly string[]) => roles.includes('Admin')

const known = [
  'PaymentSettings.StaleRevision',
  'PaymentSettings.WalletHandlerRequired',
  'PaymentSettings.WalletNameInvalid',
  'PaymentSettings.WalletVersionInvalid',
  'PaymentSettings.WalletUrlInvalid',
  'PaymentSettings.WalletConfigInvalid',
  'PaymentSettings.SavedCardLimitsInvalid',
  'PaymentSettings.CategoriesInvalid',
  'PaymentSettings.LiabilityNotAccepted',
] as const

export function paymentsErrorKey(error: unknown): string {
  if (isApiError(error, 0)) return 'payments.errors.network'
  if (isApiError(error, 403)) return 'payments.errors.forbidden'
  if (isApiError(error) && error.code && (known as readonly string[]).includes(error.code)) {
    return `payments.errors.${error.code.replace('.', '_')}`
  }
  return 'payments.errors.unexpected'
}

export const isStale = (error: unknown) => isApiError(error, 409)
