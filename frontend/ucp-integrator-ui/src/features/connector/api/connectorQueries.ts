import { queryOptions, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import {
  createConnector,
  deleteSecret,
  discardDraft,
  fetchConnector,
  fetchOperationContracts,
  fetchSecrets,
  fetchTemplates,
  fetchTestRuns,
  fetchVersion,
  publishVersion,
  rollBackTo,
  runTest,
  saveDraft,
  setSecret,
  startDraft,
  type Definition,
  type SecretChange,
} from './connectorApi'

export const connectorKeys = {
  all: ['connector'] as const,
  summary: ['connector', 'summary'] as const,
  templates: ['connector', 'templates'] as const,
  contracts: ['connector', 'contracts'] as const,
  version: (number: number) => ['connector', 'version', number] as const,
  runs: (number: number) => ['connector', 'runs', number] as const,
  secrets: ['secrets'] as const,
}

export const connectorQuery = queryOptions({
  queryKey: connectorKeys.summary,
  queryFn: ({ signal }) => fetchConnector(signal),
})

export const useConnector = () => useQuery(connectorQuery)

export const useTemplates = () =>
  useQuery({ queryKey: connectorKeys.templates, queryFn: ({ signal }) => fetchTemplates(signal), staleTime: Infinity })

/** The canonical contract only changes with a gateway release. */
export const useOperationContracts = () =>
  useQuery({
    queryKey: connectorKeys.contracts,
    queryFn: ({ signal }) => fetchOperationContracts(signal),
    staleTime: Infinity,
  })

export const useVersion = (number: number | null) =>
  useQuery({
    queryKey: connectorKeys.version(number ?? 0),
    queryFn: ({ signal }) => fetchVersion(number ?? 0, signal),
    enabled: number !== null,
  })

export const useTestRuns = (number: number | null) =>
  useQuery({
    queryKey: connectorKeys.runs(number ?? 0),
    queryFn: ({ signal }) => fetchTestRuns(number ?? 0, signal),
    enabled: number !== null,
  })

export const useSecrets = () =>
  useQuery({ queryKey: connectorKeys.secrets, queryFn: ({ signal }) => fetchSecrets(signal) })

/** Every connector change can move versions, the manifest and the stage, so it refreshes all of it. */
function useConnectorMutation<TArgs, TResult>(mutationFn: (args: TArgs) => Promise<TResult>) {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn,
    onSettled: () => queryClient.invalidateQueries({ queryKey: connectorKeys.all }),
  })
}

export const useCreateConnector = () =>
  useConnectorMutation(({ name, templateKey }: { name: string; templateKey: string | null }) =>
    createConnector(name, templateKey),
  )

export const useStartDraft = () => useConnectorMutation((fromVersion: number | null) => startDraft(fromVersion))

export const useSaveDraft = () =>
  useConnectorMutation(
    ({ number, revision, definition }: { number: number; revision: number; definition: Definition }) =>
      saveDraft(number, revision, definition),
  )

export const useDiscardDraft = () => useConnectorMutation((number: number) => discardDraft(number))

export const useRunTest = () =>
  useConnectorMutation(({ number, operationKey }: { number: number; operationKey: string | null }) =>
    runTest(number, operationKey),
  )

export const usePublish = () => useConnectorMutation((number: number) => publishVersion(number))

export const useRollBack = () => useConnectorMutation((number: number) => rollBackTo(number))

export function useSetSecret() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: ({ name, ...change }: { name: string } & SecretChange) => setSecret(name, change),
    onSettled: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: connectorKeys.secrets }),
        queryClient.invalidateQueries({ queryKey: connectorKeys.all }),
      ]),
  })
}

export function useDeleteSecret() {
  const queryClient = useQueryClient()
  return useMutation({
    mutationFn: (name: string) => deleteSecret(name),
    onSettled: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: connectorKeys.secrets }),
        queryClient.invalidateQueries({ queryKey: connectorKeys.all }),
      ]),
  })
}
