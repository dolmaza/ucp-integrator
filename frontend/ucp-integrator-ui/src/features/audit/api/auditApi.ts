import { z } from 'zod'
import { apiRequest } from '@/shared/api/httpClient'
import {
  getAuditEntryResponse,
  revealAuditEntryResponse,
  searchAuditLogResponse,
} from '@/shared/api/generated/contract.zod'

export const outcomes = ['success', 'refused', 'rejected', 'failed'] as const
export type Outcome = (typeof outcomes)[number]

export const transports = ['rest', 'mcp'] as const

/** The shopping service's operations, named as their MCP tools (the same over REST). */
export const operations = [
  'search_catalog',
  'lookup_catalog',
  'get_product',
  'create_cart',
  'get_cart',
  'update_cart',
  'cancel_cart',
  'create_checkout',
  'get_checkout',
  'update_checkout',
  'complete_checkout',
  'cancel_checkout',
  'get_order',
] as const

/** The register's filters live in the URL, so a dashboard row can link straight to its calls. */
export const auditSearchSchema = z.object({
  operation: z.string().optional().catch(undefined),
  outcome: z.enum(outcomes).optional().catch(undefined),
  transport: z.enum(transports).optional().catch(undefined),
  agent: z.string().optional().catch(undefined),
  q: z.string().optional().catch(undefined),
})
export type AuditSearch = z.infer<typeof auditSearchSchema>

export type AuditPage = z.infer<typeof searchAuditLogResponse>
export type AuditEntrySummary = AuditPage['items'][number]
export type AuditEntry = z.infer<typeof getAuditEntryResponse>
export type RevealedPayload = z.infer<typeof revealAuditEntryResponse>

export const pageSize = 50

export function fetchAuditPage(search: AuditSearch, before: string | null, signal?: AbortSignal) {
  const query = new URLSearchParams({ limit: String(pageSize) })
  for (const [key, value] of Object.entries(search)) if (value) query.set(key, value)
  if (before) query.set('before', before)
  return apiRequest(`/admin/audit?${query.toString()}`, { schema: searchAuditLogResponse, signal })
}

export const fetchAuditEntry = (id: string, signal?: AbortSignal) =>
  apiRequest(`/admin/audit/${encodeURIComponent(id)}`, { schema: getAuditEntryResponse, signal })

export const revealAuditEntry = (id: string) =>
  apiRequest(`/admin/audit/${encodeURIComponent(id)}/reveal`, { method: 'POST', schema: revealAuditEntryResponse })
