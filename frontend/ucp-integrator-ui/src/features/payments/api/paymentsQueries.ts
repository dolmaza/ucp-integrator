import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { fetchPaymentSettings, savePaymentSettings } from './paymentsApi'

export const paymentKeys = { settings: ['payments', 'settings'] as const }

export const usePaymentSettings = () =>
  useQuery({ queryKey: paymentKeys.settings, queryFn: ({ signal }) => fetchPaymentSettings(signal) })

export function useSavePaymentSettings() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: savePaymentSettings,
    onSuccess: (saved) => client.setQueryData(paymentKeys.settings, saved),
  })
}
