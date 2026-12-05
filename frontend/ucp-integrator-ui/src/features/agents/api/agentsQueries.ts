import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  decideAgent,
  fetchAgent,
  fetchAgents,
  issueApiKey,
  registerAgent,
  revokeApiKey,
  updateAgent,
  type AgentDetails,
} from './agentsApi'

export const agentKeys = {
  all: ['agents'] as const,
  list: ['agents', 'list'] as const,
  one: (id: string) => ['agents', 'one', id] as const,
}

export const useAgents = () => useQuery({ queryKey: agentKeys.list, queryFn: ({ signal }) => fetchAgents(signal) })

export const useAgent = (id: string) =>
  useQuery({ queryKey: agentKeys.one(id), queryFn: ({ signal }) => fetchAgent(id, signal) })

/** Every change answers with the agent's record: keep it, and let the registry list catch up. */
function useAgentChange<TInput>(change: (input: TInput) => Promise<AgentDetails>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: change,
    onSuccess: (saved) => {
      client.setQueryData(agentKeys.one(saved.agent.id), saved)
      void client.invalidateQueries({ queryKey: agentKeys.list })
    },
  })
}

export const useRegisterAgent = () => useAgentChange(registerAgent)
export const useUpdateAgent = () => useAgentChange(updateAgent)
export const useDecideAgent = () => useAgentChange(decideAgent)
export const useRevokeApiKey = () => useAgentChange(revokeApiKey)

export function useIssueApiKey() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: issueApiKey,
    onSuccess: () => void client.invalidateQueries({ queryKey: agentKeys.all }),
  })
}
