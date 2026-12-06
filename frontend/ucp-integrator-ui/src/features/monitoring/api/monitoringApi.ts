import { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import { getMonitoringSummaryResponse } from '@/shared/api/generated/contract.zod'

export const windows = ['1h', '24h', '7d'] as const
export type MonitoringWindow = (typeof windows)[number]

export const monitoringSearchSchema = z.object({
  window: z.enum(windows).optional().catch(undefined),
})
export type MonitoringSearch = z.infer<typeof monitoringSearchSchema>

export type MonitoringSummary = z.infer<typeof getMonitoringSummaryResponse>
export type TrafficBucket = MonitoringSummary['series'][number]
export type Breakdown = MonitoringSummary['byOperation'][number]

export const fetchSummary = (window: MonitoringWindow, signal?: AbortSignal) =>
  apiRequest(`/admin/monitoring/summary?window=${window}`, { schema: getMonitoringSummaryResponse, signal })
