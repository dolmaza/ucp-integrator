import { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import {
  getWebhookDeliveryResponse,
  listWebhookDeliveriesResponse,
  replayWebhookDeliveryResponse,
} from '@/shared/api/generated/contract.zod'

export const deliveryStatuses = ['pending', 'delivered', 'dead_lettered'] as const
export type DeliveryStatus = (typeof deliveryStatuses)[number]

/** The contract types status as any string; the API only ever answers one of three. */
const delivery = getWebhookDeliveryResponse.extend({ status: z.enum(deliveryStatuses) })
const page = listWebhookDeliveriesResponse.extend({ items: z.array(delivery) })

export type Delivery = z.infer<typeof delivery>
export type DeliveryPage = z.infer<typeof page>
export type DeliveryFilter = DeliveryStatus | 'all'

const deliveries = '/admin/webhooks/deliveries'
const one = (id: string) => `${deliveries}/${encodeURIComponent(id)}`

export const pageSize = 25

export function fetchDeliveries(
  { status, page: number }: { status: DeliveryFilter; page: number },
  signal?: AbortSignal,
) {
  const query = new URLSearchParams({ page: String(number), pageSize: String(pageSize) })
  if (status !== 'all') query.set('status', status)
  return apiRequest(`${deliveries}?${query.toString()}`, { schema: page, signal })
}

export const fetchDelivery = (id: string, signal?: AbortSignal) => apiRequest(one(id), { schema: delivery, signal })

export const replayDelivery = (id: string) =>
  apiRequest(`${one(id)}/replay`, {
    method: 'POST',
    schema: replayWebhookDeliveryResponse.extend({ status: z.enum(deliveryStatuses) }),
  })
