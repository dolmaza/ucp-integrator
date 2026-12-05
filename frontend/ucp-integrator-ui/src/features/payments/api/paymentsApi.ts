import type { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import {
  getPaymentSettingsResponse,
  updatePaymentSettingsResponse,
  type updatePaymentSettingsBody,
} from '@/shared/api/generated/contract.zod'

export type PaymentSettings = z.infer<typeof getPaymentSettingsResponse>
export type PaymentSettingsInput = z.infer<typeof updatePaymentSettingsBody>
export type PaymentPathStatus = PaymentSettings['paths'][number]
export type PaymentPath = PaymentPathStatus['path']

const settings = '/admin/payments'

export const fetchPaymentSettings = (signal?: AbortSignal) =>
  apiRequest(settings, { schema: getPaymentSettingsResponse, signal })

export const savePaymentSettings = (input: PaymentSettingsInput) =>
  apiRequest(settings, { method: 'PUT', body: input, schema: updatePaymentSettingsResponse })
