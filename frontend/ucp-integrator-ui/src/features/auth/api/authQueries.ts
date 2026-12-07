import { queryOptions, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useSessionStore } from '@/shared/session/sessionStore'
import type { AdminProfile } from '../types/profile'
import {
  beginTwoStepSetup,
  changePassword,
  disableTwoStep,
  enableTwoStep,
  fetchCurrentAdmin,
  signIn,
  signOut,
} from './authApi'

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
    mutationFn: ({ email, password, code }: { email: string; password: string; code?: string }) =>
      signIn(email, password, code),
    onSuccess: startSession,
  })
}

export function useBeginTwoStepSetup() {
  return useMutation({ mutationFn: beginTwoStepSetup })
}

/** Turning it on ends every other session and returns a new one for this browser. */
export function useEnableTwoStep() {
  const startSession = useStartSession()
  return useMutation({
    mutationFn: (code: string) => enableTwoStep(code),
    onSuccess: (enabled) => {
      startSession(enabled.session)
    },
  })
}

export function useDisableTwoStep() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (password: string) => disableTwoStep(password),
    onSuccess: (profile) => {
      queryClient.setQueryData(authKeys.currentAdmin, profile)
    },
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
