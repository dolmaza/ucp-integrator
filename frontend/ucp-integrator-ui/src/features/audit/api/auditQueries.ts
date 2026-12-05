import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { fetchAuditEntry, fetchAuditPage, revealAuditEntry, type AuditSearch } from './auditApi'

export const auditKeys = {
  page: (search: AuditSearch, before: string | null) => ['audit', 'page', search, before] as const,
  entry: (id: string) => ['audit', 'entry', id] as const,
}

export const useAuditPage = (search: AuditSearch, before: string | null) =>
  useQuery({
    queryKey: auditKeys.page(search, before),
    queryFn: ({ signal }) => fetchAuditPage(search, before, signal),
    placeholderData: keepPreviousData,
  })

export const useAuditEntry = (id: string) =>
  useQuery({ queryKey: auditKeys.entry(id), queryFn: ({ signal }) => fetchAuditEntry(id, signal) })

/**
 * The revealed payload stays with the component that asked for it and is never put in the query cache, so leaving
 * the entry forgets it. The entry is refetched so its list of reveals names this one.
 */
export function useRevealAuditEntry(id: string) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: () => revealAuditEntry(id),
    onSuccess: () => void client.invalidateQueries({ queryKey: auditKeys.entry(id) }),
  })
}
