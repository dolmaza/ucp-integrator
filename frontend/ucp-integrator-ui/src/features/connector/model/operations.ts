import type { ConnectorVersion, OperationContract, Port, TestResult, TestRun } from '../api/connectorApi'

export const ports: readonly Port[] = ['catalog', 'cart', 'fulfillment', 'order', 'payment', 'customer', 'orderEvents']

export const paymentPaths = ['hostedPage', 'walletToken', 'cashOnDelivery', 'savedToken'] as const

/** Operations grouped by port, each group in the contract's own order (the order a full test runs them). */
export function byPort(contracts: readonly OperationContract[]) {
  return ports
    .map((port) => ({ port, operations: contracts.filter((contract) => contract.port === port) }))
    .filter((group) => group.operations.length > 0)
}

export type LatestResult = { result: TestResult; run: TestRun; stale: boolean }

/**
 * The newest result of each operation across a version's runs (the API lists runs newest first), and
 * whether the definition changed since: a pass on an older revision proves nothing about the current one.
 */
export function latestResults(runs: readonly TestRun[], currentRevision: number): Map<string, LatestResult> {
  const latest = new Map<string, LatestResult>()
  for (const run of runs) {
    for (const result of run.results) {
      if (!latest.has(result.operationKey)) {
        latest.set(result.operationKey, { result, run, stale: run.definitionRevision !== currentRevision })
      }
    }
  }
  return latest
}

/** The result before the newest one for an operation: what a fresh run is compared against. */
export function previousResult(runs: readonly TestRun[], operationKey: string): TestResult | undefined {
  return runs.flatMap((run) => run.results.filter((result) => result.operationKey === operationKey))[1]
}

/** Problems are JSON pointers; those under /operations/{key} belong to that operation. */
export function problemsOf(version: ConnectorVersion, operationKey: string) {
  const prefix = `/operations/${operationKey.replaceAll('~', '~0').replaceAll('/', '~1')}`
  return version.problems.filter((problem) => problem.location === prefix || problem.location.startsWith(`${prefix}/`))
}

/** A response body as a document to click through, when it is JSON. */
export function parseBody(body: string | null | undefined): unknown {
  if (!body) return undefined
  try {
    return JSON.parse(body) as unknown
  } catch {
    return undefined
  }
}

export function canEditConnector(roles: readonly string[]) {
  return roles.includes('Admin') || roles.includes('Integrator')
}
