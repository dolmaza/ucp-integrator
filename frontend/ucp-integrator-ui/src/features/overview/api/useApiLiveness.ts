import { useQuery } from '@tanstack/react-query'
import { http } from '@/shared/api/httpClient'

export const overviewKeys = {
  liveness: ['overview', 'liveness'] as const,
}

async function fetchLiveness(signal: AbortSignal): Promise<boolean> {
  const response = await http('/alive', { signal })
  return (await response.text()) === 'Healthy'
}

export function useApiLiveness() {
  return useQuery({
    queryKey: overviewKeys.liveness,
    queryFn: ({ signal }) => fetchLiveness(signal),
    retry: false,
    refetchInterval: 30_000,
  })
}
