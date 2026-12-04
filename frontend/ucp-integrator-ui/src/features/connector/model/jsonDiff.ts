import { pathOf, type Segment } from './jsonPath'

export type Change =
  | { kind: 'added'; path: string; after: unknown }
  | { kind: 'removed'; path: string; before: unknown }
  | { kind: 'changed'; path: string; before: unknown; after: unknown }

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

/**
 * Every leaf that differs between two JSON documents, as JSONPaths in document order. Objects are
 * compared by key regardless of key order (Postgres jsonb reorders keys); arrays by position.
 */
export function jsonDiff(before: unknown, after: unknown, at: Segment[] = []): Change[] {
  if (isObject(before) && isObject(after)) {
    const keys = [...new Set([...Object.keys(before), ...Object.keys(after)])]
    return keys.flatMap((key) => {
      if (!(key in after)) return [{ kind: 'removed' as const, path: pathOf([...at, key]), before: before[key] }]
      if (!(key in before)) return [{ kind: 'added' as const, path: pathOf([...at, key]), after: after[key] }]
      return jsonDiff(before[key], after[key], [...at, key])
    })
  }

  if (Array.isArray(before) && Array.isArray(after)) {
    return Array.from({ length: Math.max(before.length, after.length) }, (_, index) => {
      if (index >= after.length)
        return [{ kind: 'removed' as const, path: pathOf([...at, index]), before: before[index] }]
      if (index >= before.length) return [{ kind: 'added' as const, path: pathOf([...at, index]), after: after[index] }]
      return jsonDiff(before[index], after[index], [...at, index])
    }).flat()
  }

  if (before === undefined && after === undefined) return []
  if (before === undefined) return [{ kind: 'added', path: pathOf(at), after }]
  if (after === undefined) return [{ kind: 'removed', path: pathOf(at), before }]
  return Object.is(before, after) ? [] : [{ kind: 'changed', path: pathOf(at), before, after }]
}

/** A value as it reads in a diff row: JSON, so strings keep their quotes and null stays visible. */
export function showValue(value: unknown): string {
  return JSON.stringify(value) ?? 'undefined'
}
