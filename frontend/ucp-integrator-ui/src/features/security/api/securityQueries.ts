import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  fetchSecurityPolicy,
  fetchSigningKeys,
  revokeSigningKey,
  rotateSigningKey,
  saveSecurityPolicy,
} from './securityApi'

export const securityKeys = {
  policy: ['security', 'policy'] as const,
  signingKeys: ['security', 'signing-keys'] as const,
}

export const useSecurityPolicy = () =>
  useQuery({ queryKey: securityKeys.policy, queryFn: ({ signal }) => fetchSecurityPolicy(signal) })

export function useSaveSecurityPolicy() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: saveSecurityPolicy,
    onSuccess: (saved) => client.setQueryData(securityKeys.policy, saved),
  })
}

export const useSigningKeys = () =>
  useQuery({ queryKey: securityKeys.signingKeys, queryFn: ({ signal }) => fetchSigningKeys(signal) })

function useKeyChange<TInput, TResult>(change: (input: TInput) => Promise<TResult>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: change,
    onSettled: () => client.invalidateQueries({ queryKey: securityKeys.signingKeys }),
  })
}

export const useRotateSigningKey = () => useKeyChange(rotateSigningKey)
export const useRevokeSigningKey = () => useKeyChange(revokeSigningKey)
