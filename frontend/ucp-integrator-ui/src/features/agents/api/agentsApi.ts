import { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import {
  approveAgentResponse,
  denyAgentResponse,
  getAgentResponse,
  listAgentsResponse,
  revokeAgentApiKeyResponse,
  updateAgentResponse,
  type registerAgentBody,
  type updateAgentBody,
} from '@/shared/api/generated/contract.zod'

export type AgentSummary = z.infer<typeof listAgentsResponse>[number]
export type AgentStatus = AgentSummary['status']
export type AgentDetails = z.infer<typeof getAgentResponse>
export type ApiKey = AgentDetails['apiKeys'][number]
export type RegisterAgentInput = z.infer<typeof registerAgentBody>
export type UpdateAgentInput = z.infer<typeof updateAgentBody>

/** The 201 bodies the generator leaves out: the new agent's record, and a key with its one-time secret. */
const registerAgentResponse = getAgentResponse
const issuedApiKeyResponse = z.object({ key: getAgentResponse.shape.apiKeys.element, secret: z.string() })
export type IssuedApiKey = z.infer<typeof issuedApiKeyResponse>

const agents = '/admin/agents'
const agent = (id: string) => `${agents}/${encodeURIComponent(id)}`

export const fetchAgents = (signal?: AbortSignal) => apiRequest(agents, { schema: listAgentsResponse, signal })

export const fetchAgent = (id: string, signal?: AbortSignal) =>
  apiRequest(agent(id), { schema: getAgentResponse, signal })

export const registerAgent = (input: RegisterAgentInput) =>
  apiRequest(agents, { method: 'POST', body: input, schema: registerAgentResponse })

export const updateAgent = ({ id, ...input }: UpdateAgentInput & { id: string }) =>
  apiRequest(agent(id), { method: 'PUT', body: input, schema: updateAgentResponse })

export const decideAgent = ({ id, decision }: { id: string; decision: 'approve' | 'deny' }) =>
  apiRequest(`${agent(id)}/${decision}`, {
    method: 'POST',
    schema: decision === 'approve' ? approveAgentResponse : denyAgentResponse,
  })

export const issueApiKey = ({ id, label }: { id: string; label: string | null }) =>
  apiRequest(`${agent(id)}/api-keys`, { method: 'POST', body: { label }, schema: issuedApiKeyResponse })

export const revokeApiKey = ({ id, keyId }: { id: string; keyId: string }) =>
  apiRequest(`${agent(id)}/api-keys/${encodeURIComponent(keyId)}`, {
    method: 'DELETE',
    schema: revokeAgentApiKeyResponse,
  })
