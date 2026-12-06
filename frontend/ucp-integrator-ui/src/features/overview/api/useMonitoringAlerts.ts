import { useQuery } from '@tanstack/react-query'
import type { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import { getMonitoringAlertsResponse } from '@/shared/api/generated/contract.zod'

export type MonitoringAlerts = z.infer<typeof getMonitoringAlertsResponse>
export type MonitoringAlert = MonitoringAlerts['alerts'][number]

export const alertKeys = { all: ['overview', 'alerts'] as const }

/** Judged by the API on the last quarter hour; checked again every minute while the overview is open. */
export const useMonitoringAlerts = () =>
  useQuery({
    queryKey: alertKeys.all,
    queryFn: ({ signal }) => apiRequest('/admin/monitoring/alerts', { schema: getMonitoringAlertsResponse, signal }),
    refetchInterval: 60_000,
  })
