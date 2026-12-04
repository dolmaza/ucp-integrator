import { queryOptions, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useSessionStore } from '@/shared/session/sessionStore'
import type { AdminProfile } from '../types/profile'
import { changePassword, fetchCurrentAdmin, signIn, signOut } from './authApi'

export const authKeys = {
  currentAdmin: ['auth', 'current-admin'] as const,
}

export const currentAdminQuery = queryOptions({
  queryKey: authKeys.currentAdmin,
  queryFn: ({ signal }) => fetchCurrentAdmin(signal),
  staleTime: 5 * 60_000,
  retry: false,
})

export function useCurrentAdmin() {
  return useQuery(currentAdminQuery)
}

function useStartSession() {
  const queryClient = useQueryClient()
  const start = useSessionStore((s) => s.start)
  return (session: { accessToken: string; accessTokenExpiresAt: string; profile: AdminProfile }) => {
    start(session.accessToken, session.accessTokenExpiresAt)
    queryClient.setQueryData(authKeys.currentAdmin, session.profile)
    return session.profile
  }
}

export function useSignIn() {
  const startSession = useStartSession()
  return useMutation({
    mutationFn: ({ email, password }: { email: string; password: string }) => signIn(email, password),
    onSuccess: startSession,
  })
}

export function useChangePassword() {
  const startSession = useStartSession()
  return useMutation({
    mutationFn: ({ currentPassword, newPassword }: { currentPassword: string; newPassword: string }) =>
      changePassword(currentPassword, newPassword),
    onSuccess: startSession,
  })
}

export function useSignOut() {
  const queryClient = useQueryClient()
  const end = useSessionStore((s) => s.end)
  return useMutation({
    mutationFn: signOut,
    // The local session ends even when the server can't be reached; the cookie expires on its own.
    onSettled: () => {
      end()
      queryClient.clear()
    },
  })
}
