import type { QueryClient } from '@tanstack/react-query'
import { isApiError, refreshAccessToken } from '@/shared/api/httpClient'
import { useSessionStore } from '@/shared/session/sessionStore'
import type { AdminProfile } from '../types/profile'
import { currentAdminQuery } from './authQueries'

/**
 * The signed-in admin, restoring the session from the refresh cookie after a reload.
 * Null when there is no session to restore.
 */
export async function resolveSession(queryClient: QueryClient): Promise<AdminProfile | null> {
  if (!useSessionStore.getState().accessToken && !(await refreshAccessToken())) {
    return null
  }

  try {
    return await queryClient.ensureQueryData(currentAdminQuery)
  } catch (error) {
    if (isApiError(error, 401)) {
      useSessionStore.getState().end()
      return null
    }
    throw error
  }
}
