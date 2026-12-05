import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  fetchAgentOptions,
  fetchClients,
  fetchIdentitySettings,
  fetchLinks,
  registerClient,
  revokeLink,
  rotateClientSecret,
  saveIdentitySettings,
  sendTestSms,
  storeBrevoKey,
  updateClient,
} from './identityApi'

export const identityKeys = {
  all: ['identity'] as const,
  settings: ['identity', 'settings'] as const,
  clients: ['identity', 'clients'] as const,
  links: (includeRevoked: boolean) => ['identity', 'links', includeRevoked] as const,
  agents: ['identity', 'agents'] as const,
}

export const useIdentitySettings = () =>
  useQuery({ queryKey: identityKeys.settings, queryFn: ({ signal }) => fetchIdentitySettings(signal) })

export function useSaveIdentitySettings() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: saveIdentitySettings,
    onSuccess: (saved) => client.setQueryData(identityKeys.settings, saved),
  })
}

/** Storing the key changes whether SMS is ready, so the readiness checklist reloads. */
export function useStoreBrevoKey() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: storeBrevoKey,
    onSuccess: () => client.invalidateQueries({ queryKey: identityKeys.settings }),
  })
}

export const useSendTestSms = () => useMutation({ mutationFn: sendTestSms })

export const useClients = () =>
  useQuery({ queryKey: identityKeys.clients, queryFn: ({ signal }) => fetchClients(signal) })

export const useAgentOptions = (enabled: boolean) =>
  useQuery({ queryKey: identityKeys.agents, queryFn: ({ signal }) => fetchAgentOptions(signal), enabled })

function useIdentityChange<TInput, TResult>(change: (input: TInput) => Promise<TResult>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: change,
    onSettled: () => client.invalidateQueries({ queryKey: identityKeys.all }),
  })
}

export const useRegisterClient = () => useIdentityChange(registerClient)
export const useUpdateClient = () => useIdentityChange(updateClient)
export const useRotateClientSecret = () => useIdentityChange(rotateClientSecret)
export const useRevokeLink = () => useIdentityChange(revokeLink)

export const useLinks = (includeRevoked: boolean) =>
  useQuery({
    queryKey: identityKeys.links(includeRevoked),
    queryFn: ({ signal }) => fetchLinks(includeRevoked, signal),
  })
