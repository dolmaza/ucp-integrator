import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { fetchSummary, type MonitoringWindow } from './monitoringApi'

export const monitoringKeys = {
  summary: (window: MonitoringWindow) => ['monitoring', 'summary', window] as const,
}

/** The window keeps its last render while the next one loads, so switching never blanks the charts. */
export const useMonitoringSummary = (window: MonitoringWindow) =>
  useQuery({
    queryKey: monitoringKeys.summary(window),
    queryFn: ({ signal }) => fetchSummary(window, signal),
    placeholderData: keepPreviousData,
    refetchInterval: 30_000,
  })
