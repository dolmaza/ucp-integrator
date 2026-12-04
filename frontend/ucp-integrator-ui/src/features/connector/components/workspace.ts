import { createContext, useContext } from 'react'
import type { Connector, ConnectorVersion, Definition, OperationContract, TestRun } from '../api/connectorApi'
import type { ConnectorSearch } from '../model/search'

export type Workspace = {
  connector: Connector
  version: ConnectorVersion
  /** The definition as edited here; equal to the saved one until something changes. */
  definition: Definition
  setDefinition: (update: (definition: Definition) => Definition) => void
  dirty: boolean
  /** Drops local edits once the server holds them (after a save) or on revert. */
  clearEdits: () => void
  /** The signed-in admin may change the integration (Admin or Integrator). */
  canEdit: boolean
  /** This version can still be changed: a draft (tested or not) the admin may edit. */
  editable: boolean
  contracts: readonly OperationContract[]
  runs: readonly TestRun[]
  search: ConnectorSearch
  go: (search: ConnectorSearch) => void
}

export const WorkspaceContext = createContext<Workspace | null>(null)

export function useWorkspace(): Workspace {
  const workspace = useContext(WorkspaceContext)
  if (!workspace) throw new Error('useWorkspace outside the connector workspace')
  return workspace
}
