import { QueryCache, QueryClient } from '@tanstack/react-query'
import { isApiError } from '@/shared/api/httpClient'
import { useSessionStore } from '@/shared/session/sessionStore'

const sessionLostListeners = new Set<() => void>()

/** Called when a query gets a 401 the refresh could not cure: the session is gone. */
export function onSessionLost(listener: () => void) {
  sessionLostListeners.add(listener)
  return () => sessionLostListeners.delete(listener)
}

export const queryClient = new QueryClient({
  defaultOptions: { queries: { staleTime: 30_000 } },
  queryCache: new QueryCache({
    onError: (error) => {
      if (!isApiError(error, 401) || !useSessionStore.getState().accessToken) return
      useSessionStore.getState().end()
      sessionLostListeners.forEach((listener) => listener())
    },
  }),
})
