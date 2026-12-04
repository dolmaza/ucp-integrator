import { useQuery } from '@tanstack/react-query'
import { http } from '@/shared/api/httpClient'

export const overviewKeys = {
  gatewayHealth: ['overview', 'gateway-health'] as const,
}

/** Readiness, not liveness: healthy only when the API can also reach its database. */
async function fetchGatewayHealthy(signal: AbortSignal): Promise<boolean> {
  try {
    const response = await http('/health', { signal })
    return (await response.text()) === 'Healthy'
  } catch {
    return false
  }
}

export function useGatewayHealth() {
  return useQuery({
    queryKey: overviewKeys.gatewayHealth,
    queryFn: ({ signal }) => fetchGatewayHealthy(signal),
    retry: false,
    refetchInterval: 30_000,
  })
}
