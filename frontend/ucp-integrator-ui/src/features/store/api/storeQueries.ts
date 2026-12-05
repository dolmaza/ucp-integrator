import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { fetchShippingRules, fetchStoreSettings, saveShippingRules, saveStoreSettings } from './storeApi'

export const storeKeys = {
  settings: ['store', 'settings'] as const,
  shippingRules: ['store', 'shipping-rules'] as const,
}

export const useStoreSettings = () =>
  useQuery({ queryKey: storeKeys.settings, queryFn: ({ signal }) => fetchStoreSettings(signal) })

export function useSaveStoreSettings() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: saveStoreSettings,
    onSuccess: (saved) => client.setQueryData(storeKeys.settings, saved),
  })
}

export const useShippingRules = () =>
  useQuery({ queryKey: storeKeys.shippingRules, queryFn: ({ signal }) => fetchShippingRules(signal) })

export function useSaveShippingRules() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: saveShippingRules,
    onSuccess: (saved) => client.setQueryData(storeKeys.shippingRules, saved),
  })
}
