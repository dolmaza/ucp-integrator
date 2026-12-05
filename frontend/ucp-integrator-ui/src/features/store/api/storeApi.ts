import type { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import {
  getShippingRulesResponse,
  getStoreSettingsResponse,
  saveShippingRulesResponse,
  updateStoreSettingsResponse,
  type saveShippingRulesBody,
  type updateStoreSettingsBody,
} from '@/shared/api/generated/contract.zod'

export type StoreSettings = z.infer<typeof getStoreSettingsResponse>
export type StoreSettingsInput = z.infer<typeof updateStoreSettingsBody>
export type BuyerFields = StoreSettings['buyerFields']
export type ContactRequirement = BuyerFields['contact']
export type ShippingRules = z.infer<typeof getShippingRulesResponse>
export type ShippingRulesInput = z.infer<typeof saveShippingRulesBody>
export type ShippingRate = ShippingRules['rates'][number]
export type RateKind = ShippingRate['kind']

const storeSettings = '/admin/store-settings'
const shippingRules = '/admin/shipping-rules'

export const fetchStoreSettings = (signal?: AbortSignal) =>
  apiRequest(storeSettings, { schema: getStoreSettingsResponse, signal })

export const saveStoreSettings = (input: StoreSettingsInput) =>
  apiRequest(storeSettings, { method: 'PUT', body: input, schema: updateStoreSettingsResponse })

export const fetchShippingRules = (signal?: AbortSignal) =>
  apiRequest(shippingRules, { schema: getShippingRulesResponse, signal })

export const saveShippingRules = (input: ShippingRulesInput) =>
  apiRequest(shippingRules, { method: 'PUT', body: input, schema: saveShippingRulesResponse })
