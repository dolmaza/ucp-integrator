import type { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import {
  getSecurityPolicyResponse,
  listSigningKeysResponse,
  rotateSigningKeyResponse,
  updateSecurityPolicyResponse,
  type updateSecurityPolicyBody,
} from '@/shared/api/generated/contract.zod'

export type SecurityPolicy = z.infer<typeof getSecurityPolicyResponse>
export type SecurityPolicyInput = z.infer<typeof updateSecurityPolicyBody>
export type NewAgentStatus = SecurityPolicy['newAgentStatus']
export type SigningKey = z.infer<typeof listSigningKeysResponse>[number]

const policy = '/admin/security-policy'
const keys = '/admin/signing-keys'

export const fetchSecurityPolicy = (signal?: AbortSignal) =>
  apiRequest(policy, { schema: getSecurityPolicyResponse, signal })

export const saveSecurityPolicy = (input: SecurityPolicyInput) =>
  apiRequest(policy, { method: 'PUT', body: input, schema: updateSecurityPolicyResponse })

export const fetchSigningKeys = (signal?: AbortSignal) => apiRequest(keys, { schema: listSigningKeysResponse, signal })

export const rotateSigningKey = () => apiRequest(`${keys}/rotate`, { method: 'POST', schema: rotateSigningKeyResponse })

export const revokeSigningKey = (keyId: string) =>
  apiRequest(`${keys}/${encodeURIComponent(keyId)}/revoke`, { method: 'POST' })
