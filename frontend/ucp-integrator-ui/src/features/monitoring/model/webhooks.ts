import type { StampTone } from '@/components/Stamp'
import { isApiError } from '@/shared/api/httpClient'
import type { DeliveryStatus } from '../api/webhooksApi'

export const statusTone = {
  pending: 'pending',
  delivered: 'cleared',
  dead_lettered: 'refused',
} satisfies Record<DeliveryStatus, StampTone>

/** Mirrors the API's ManageIntegration policy: viewers read the queue, admins and integrators replay. */
export const canReplay = (roles: readonly string[]) => roles.includes('Admin') || roles.includes('Integrator')

/** Where an agent platform takes its events, as an operator recognises it. */
export function endpointHost(url: string) {
  try {
    return new URL(url).host
  } catch {
    return url
  }
}

const known = ['Webhook.NotFound', 'Webhook.NotDeadLettered', 'Webhook.ChangedConcurrently'] as const

/** The i18n key that explains a failed replay, from the API's error code. */
export function webhookErrorKey(error: unknown): string {
  if (isApiError(error, 0)) return 'monitoring.errors.network'
  if (isApiError(error, 403)) return 'monitoring.errors.forbidden'
  if (isApiError(error) && error.code && (known as readonly string[]).includes(error.code)) {
    return `monitoring.errors.${error.code.replace('.', '_')}`
  }
  return 'monitoring.errors.unexpected'
}
