import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { fetchDelivery, fetchDeliveries, replayDelivery, type DeliveryFilter } from './webhooksApi'

export const webhookKeys = {
  all: ['webhooks'] as const,
  list: (status: DeliveryFilter, page: number) => ['webhooks', 'list', status, page] as const,
  one: (id: string) => ['webhooks', 'one', id] as const,
}

/** Retries come every few seconds, so an open queue keeps itself current. */
const refresh = 15_000

export const useDeliveries = (status: DeliveryFilter, page: number) =>
  useQuery({
    queryKey: webhookKeys.list(status, page),
    queryFn: ({ signal }) => fetchDeliveries({ status, page }, signal),
    placeholderData: keepPreviousData,
    refetchInterval: refresh,
  })

export const useDelivery = (id: string) =>
  useQuery({
    queryKey: webhookKeys.one(id),
    queryFn: ({ signal }) => fetchDelivery(id, signal),
    refetchInterval: refresh,
  })

/** A replay answers with the delivery back in the queue: keep it, and let every list catch up. */
export function useReplayDelivery() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: replayDelivery,
    onSuccess: (saved) => {
      client.setQueryData(webhookKeys.one(saved.id), saved)
      void client.invalidateQueries({ queryKey: ['webhooks', 'list'] })
    },
  })
}
