import type { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import {
  getIdentityLinkingSettingsResponse,
  listAgentsResponse,
  listIdentityLinksResponse,
  listOAuthClientsResponse,
  rotateOAuthClientSecretResponse,
  sendTestSmsResponse,
  updateIdentityLinkingSettingsResponse,
  updateOAuthClientResponse,
  type registerOAuthClientBody,
  type updateIdentityLinkingSettingsBody,
  type updateOAuthClientBody,
} from '@/shared/api/generated/contract.zod'

export type IdentitySettings = z.infer<typeof getIdentityLinkingSettingsResponse>
export type IdentitySettingsInput = z.infer<typeof updateIdentityLinkingSettingsBody>
export type OAuthClient = z.infer<typeof listOAuthClientsResponse>[number]
export type OAuthClientInput = z.infer<typeof registerOAuthClientBody>
export type OAuthClientUpdate = z.infer<typeof updateOAuthClientBody>
export type ClientCredentials = z.infer<typeof rotateOAuthClientSecretResponse>
export type IdentityLink = z.infer<typeof listIdentityLinksResponse>[number]
export type AgentOption = z.infer<typeof listAgentsResponse>[number]

/** The vault entry the Brevo adapter reads its API key from. */
export const brevoKeySecret = 'brevo-api-key'

const base = '/admin/identity-linking'

export const fetchIdentitySettings = (signal?: AbortSignal) =>
  apiRequest(base, { schema: getIdentityLinkingSettingsResponse, signal })

export const saveIdentitySettings = (input: IdentitySettingsInput) =>
  apiRequest(base, { method: 'PUT', body: input, schema: updateIdentityLinkingSettingsResponse })

export const sendTestSms = (input: { phone: string; locale: string | null }) =>
  apiRequest(`${base}/test-sms`, { method: 'POST', body: input, schema: sendTestSmsResponse })

export const storeBrevoKey = (value: string) =>
  apiRequest(`/admin/secrets/${brevoKeySecret}`, { method: 'PUT', body: { value } })

export const fetchClients = (signal?: AbortSignal) =>
  apiRequest(`${base}/clients`, { schema: listOAuthClientsResponse, signal })

export const registerClient = (input: OAuthClientInput) =>
  apiRequest(`${base}/clients`, { method: 'POST', body: input, schema: rotateOAuthClientSecretResponse })

export const updateClient = ({ id, ...input }: OAuthClientUpdate & { id: string }) =>
  apiRequest(`${base}/clients/${id}`, { method: 'PUT', body: input, schema: updateOAuthClientResponse })

export const rotateClientSecret = (id: string) =>
  apiRequest(`${base}/clients/${id}/rotate-secret`, { method: 'POST', schema: rotateOAuthClientSecretResponse })

export const fetchLinks = (includeRevoked: boolean, signal?: AbortSignal) =>
  apiRequest(`${base}/links?includeRevoked=${includeRevoked}`, { schema: listIdentityLinksResponse, signal })

export const revokeLink = (id: string) => apiRequest(`${base}/links/${id}/revoke`, { method: 'POST' })

/** The agents a client can be bound to: the store's agent registry. */
export const fetchAgentOptions = (signal?: AbortSignal) =>
  apiRequest('/admin/agents', { schema: listAgentsResponse, signal })
