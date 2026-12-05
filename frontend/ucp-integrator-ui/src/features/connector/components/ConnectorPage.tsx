import { useNavigate } from '@tanstack/react-router'
import { useCallback, useMemo, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Alert } from '@/components/Alert'
import { useCurrentAdmin } from '@/features/auth'
import type { Connector, Definition } from '../api/connectorApi'
import { useConnector, useOperationContracts, useRunTest, useTestRuns, useVersion } from '../api/connectorQueries'
import { actionErrorKey } from '../model/errors'
import { jsonDiff } from '../model/jsonDiff'
import { canEditConnector } from '../model/operations'
import type { ConnectorSearch } from '../model/search'
import { ConnectionTab } from './connection/ConnectionTab'
import { ConnectorHeader } from './ConnectorHeader'
import { OperationsTab } from './operations/OperationsTab'
import { OverviewTab } from './overview/OverviewTab'
import { SetupSheet } from './SetupSheet'
import { UnsavedBar } from './UnsavedBar'
import { WorkspaceTabs } from './WorkspaceTabs'
import { WorkspaceContext, type Workspace } from './workspace'

export function ConnectorPage({ search }: { search: ConnectorSearch }) {
  const { t } = useTranslation()
  const connector = useConnector()
  const admin = useCurrentAdmin()
  const canEdit = canEditConnector(admin.data?.roles ?? [])

  if (connector.isPending) return <Loading />
  if (connector.isError) return <Alert>{t('connector.errors.load')}</Alert>
  if (connector.data === null) return <SetupSheet canEdit={canEdit} />

  const number =
    search.version ??
    connector.data.openDraftVersion ??
    connector.data.activeVersion ??
    connector.data.versions[0]?.number ??
    1

  return <VersionWorkspace key={number} connector={connector.data} number={number} search={search} canEdit={canEdit} />
}

function Loading() {
  const { t } = useTranslation()
  return (
    <p role="status" className="mx-auto w-full max-w-6xl text-sm text-ink-muted">
      {t('connector.common.loading')}
    </p>
  )
}

type VersionWorkspaceProps = { connector: Connector; number: number; search: ConnectorSearch; canEdit: boolean }

function VersionWorkspace({ connector, number, search, canEdit }: VersionWorkspaceProps) {
  const { t } = useTranslation()
  const navigate = useNavigate()
  const version = useVersion(number)
  const contracts = useOperationContracts()
  const runs = useTestRuns(number)
  const [edited, setEdited] = useState<Definition | null>(null)
  const test = useRunTest()
  const [notice, setNotice] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)

  const saved = version.data?.definition
  const definition = edited ?? saved
  const dirty = useMemo(
    () => edited !== null && saved !== undefined && jsonDiff(saved, edited).length > 0,
    [edited, saved],
  )

  const setDefinition = useCallback(
    (update: (current: Definition) => Definition) => {
      if (saved) setEdited((current) => update(current ?? saved))
    },
    [saved],
  )

  const go = useCallback((next: ConnectorSearch) => void navigate({ to: '/connector', search: next }), [navigate])

  const act = useCallback(
    async (action: () => Promise<unknown>, done?: string) => {
      setError(null)
      setNotice(null)
      try {
        await action()
        if (done) setNotice(done)
        return true
      } catch (failure) {
        setError(t(actionErrorKey(failure)))
        return false
      }
    },
    [t],
  )

  const testAll = () =>
    act(async () => {
      const result = await test.mutateAsync({ number, operationKey: null })
      const failed = result.run.results.filter((r) => !r.passed).length
      setNotice(
        result.run.passed
          ? t('connector.header.testPassed', { count: result.run.results.length })
          : t('connector.header.testFailed', { failed, count: result.run.results.length }),
      )
    })

  if (version.isError) return <Alert>{t('connector.errors.versionLoad', { number })}</Alert>
  if (contracts.isError) return <Alert>{t('connector.errors.load')}</Alert>
  if (!version.data || !definition || !contracts.data) return <Loading />

  const workspace: Workspace = {
    connector,
    version: version.data,
    definition,
    setDefinition,
    dirty,
    clearEdits: () => setEdited(null),
    canEdit,
    editable: canEdit && version.data.status !== 'published',
    contracts: contracts.data,
    runs: runs.data ?? [],
    search,
    go,
    act,
    testAll,
    testing: test.isPending,
    notice,
    error,
  }
  const tab = search.tab ?? 'overview'

  return (
    <WorkspaceContext value={workspace}>
      <div className="mx-auto flex w-full max-w-6xl flex-col gap-6">
        <ConnectorHeader />
        <div>
          <WorkspaceTabs current={tab} />
          {/* The panel's first sheet sits on the tab rule, so the open tab reads as its folder tab. */}
          <div id="connector-tab-panel" className="-mt-px">
            {tab === 'overview' && <OverviewTab />}
            {tab === 'operations' && <OperationsTab />}
            {tab === 'connection' && <ConnectionTab />}
          </div>
        </div>
        {dirty && workspace.editable && <UnsavedBar />}
      </div>
    </WorkspaceContext>
  )
}
