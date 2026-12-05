import { z } from 'zod'

export const connectorTabs = ['overview', 'operations', 'connection'] as const
export type ConnectorTab = (typeof connectorTabs)[number]

/** The workspace lives in the URL: which tab, which version and which operation is open. */
export const connectorSearchSchema = z.object({
  tab: z.enum(connectorTabs).optional().catch(undefined),
  version: z.coerce.number().int().positive().optional().catch(undefined),
  op: z.string().max(100).optional().catch(undefined),
})

export type ConnectorSearch = z.infer<typeof connectorSearchSchema>
