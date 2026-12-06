import type { z } from 'zod'
import { apiRequest, isApiError } from '@/shared/api/httpClient'
import {
  getConnectorResponse,
  getConnectorVersionResponse,
  getOperationContractsResponse,
  listConnectorTemplatesResponse,
  listConnectorTestRunsResponse,
  listSecretsResponse,
  runConnectorTestResponse,
  saveDraftResponse,
} from '@/shared/api/generated/contract.zod'

export type Connector = z.infer<typeof getConnectorResponse>
export type ConnectorVersion = z.infer<typeof getConnectorVersionResponse>
export type VersionStatus = ConnectorVersion['status']
export type Definition = ConnectorVersion['definition']
export type OperationDefinition = NonNullable<Definition['operations']>[string]
export type ErrorRule = NonNullable<OperationDefinition['errors']>[number]
export type Manifest = ConnectorVersion['manifest']
export type Port = Manifest['ports'][number]['port']
export type PaymentPath = Manifest['paymentPaths'][number]
export type OperationContract = z.infer<typeof getOperationContractsResponse>[number]
export type ConnectorTemplate = z.infer<typeof listConnectorTemplatesResponse>[number]
export type TestRun = z.infer<typeof listConnectorTestRunsResponse>[number]
export type TestResult = TestRun['results'][number]
export type Secret = z.infer<typeof listSecretsResponse>[number]

const connector = '/admin/connector'
const version = (number: number) => `${connector}/versions/${number}`

/** The connector, or null while none has been set up (the API answers 404). */
export async function fetchConnector(signal?: AbortSignal): Promise<Connector | null> {
  try {
    return await apiRequest(connector, { schema: getConnectorResponse, signal })
  } catch (error) {
    if (isApiError(error, 404)) return null
    throw error
  }
}

export const fetchTemplates = (signal?: AbortSignal) =>
  apiRequest(`${connector}/templates`, { schema: listConnectorTemplatesResponse, signal })

export const fetchOperationContracts = (signal?: AbortSignal) =>
  apiRequest(`${connector}/operations`, { schema: getOperationContractsResponse, signal })

export const fetchVersion = (number: number, signal?: AbortSignal) =>
  apiRequest(version(number), { schema: getConnectorVersionResponse, signal })

export const fetchTestRuns = (number: number, signal?: AbortSignal) =>
  apiRequest(`${version(number)}/test-runs?limit=20`, { schema: listConnectorTestRunsResponse, signal })

export const createConnector = (name: string, templateKey: string | null) =>
  apiRequest(connector, { method: 'POST', body: { name, templateKey } })

export const startDraft = (fromVersion: number | null) =>
  apiRequest(`${connector}/drafts`, { method: 'POST', body: { fromVersion } })

export const saveDraft = (number: number, definitionRevision: number, definition: Definition) =>
  apiRequest(`${version(number)}/definition`, {
    method: 'PUT',
    body: { definitionRevision, definition },
    schema: saveDraftResponse,
  })

export const discardDraft = (number: number) => apiRequest(version(number), { method: 'DELETE' })

export const runTest = (number: number, operationKey: string | null) =>
  apiRequest(`${version(number)}/test-runs`, {
    method: 'POST',
    body: { operationKey },
    schema: runConnectorTestResponse,
  })

export const publishVersion = (number: number) => apiRequest(`${version(number)}/publish`, { method: 'POST' })

export const rollBackTo = (number: number) => apiRequest(`${version(number)}/rollback`, { method: 'POST' })

export const fetchSecrets = (signal?: AbortSignal) =>
  apiRequest('/admin/secrets', { schema: listSecretsResponse, signal })

/** `allowedHosts` (admin only) says where a connector may send the secret; left out, the hosts stay as they are. */
export type SecretChange = { value?: string; allowedHosts?: string[] }

export const setSecret = (name: string, change: SecretChange) =>
  apiRequest(`/admin/secrets/${encodeURIComponent(name)}`, { method: 'PUT', body: change })

export const deleteSecret = (name: string) =>
  apiRequest(`/admin/secrets/${encodeURIComponent(name)}`, { method: 'DELETE' })
