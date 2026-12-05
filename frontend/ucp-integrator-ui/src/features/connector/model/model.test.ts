import { describe, expect, it } from 'vitest'
import { jsonDiff } from './jsonDiff'
import { parsePath, pathOf, relativePath } from './jsonPath'
import { fieldRows, mappingAt, updateMapping, type SchemaNode } from './mapping'
import { latestResults, problemsOf } from './operations'

describe('jsonPath', () => {
  it('writes the paths the mapper reads', () => {
    expect(pathOf([])).toBe('$')
    expect(pathOf(['data', 0, 'name'])).toBe('$.data[0].name')
    expect(pathOf(['items', '*'])).toBe('$.items[*]')
    expect(pathOf(['odd key', "it's"])).toBe("$['odd key']['it\\'s']")
  })

  it('reads simple paths back and refuses richer JSONPath', () => {
    expect(parsePath("$.data[*].totals['grand total'][2]")).toEqual(['data', '*', 'totals', 'grand total', 2])
    expect(parsePath('$')).toEqual([])
    expect(parsePath('$..price')).toBeNull()
    expect(parsePath('$.data[?(@.id)]')).toBeNull()
    expect(parsePath('data')).toBeNull()
  })

  it('makes a clicked value relative to the list item the field is read from', () => {
    expect(relativePath(['data', 3, 'price'], ['data', '*'])).toEqual({ path: '$.price', outside: false })
    expect(relativePath(['data', 3], ['data', '*'])).toEqual({ path: '$', outside: false })
    expect(relativePath(['meta', 'page'], ['data', '*'])).toEqual({ path: '$.meta.page', outside: true })
    expect(relativePath(['meta', 'page'], [])).toEqual({ path: '$.meta.page', outside: false })
    expect(relativePath(['meta'], null)).toEqual({ path: '$.meta', outside: false })
  })
})

const money: SchemaNode = {
  type: 'object',
  properties: { amountMinor: { type: 'integer' }, currency: { type: 'string' } },
  required: ['amountMinor', 'currency'],
}
const output: SchemaNode = {
  type: 'object',
  required: ['items'],
  properties: {
    items: {
      type: 'array',
      items: {
        type: 'object',
        required: ['id'],
        properties: {
          id: { type: 'string' },
          price: money,
          imageUrls: { type: ['array', 'null'], items: { type: 'string' } },
        },
      },
    },
    nextCursor: { type: ['string', 'null'] },
  },
}

describe('mapping', () => {
  const mapping = {
    fields: {
      items: {
        path: '$.data[*]',
        items: { fields: { id: { path: '$.id' }, imageUrls: { path: '$.images[*]', items: { path: '$' } } } },
      },
    },
  }

  it('lists every canonical field, mapped or not, with the context its path is read in', () => {
    const [items, nextCursor] = fieldRows(output, mapping)

    expect(items?.kind).toBe('list')
    expect(items?.children.map((row) => row.name)).toEqual(['id', 'price', 'imageUrls'])
    expect(items?.children[0]?.context).toEqual(['data', '*'])
    expect(items?.children[0]?.required).toBe(true)
    expect(items?.children[1]?.children.map((row) => row.name)).toEqual(['amountMinor', 'currency'])
    expect(items?.children[2]?.element?.context).toEqual(['data', '*', 'images', '*'])
    expect(nextCursor).toMatchObject({ kind: 'value', mapping: undefined, required: false })
  })

  it('writes a path deep in the tree and prunes what is left empty', () => {
    const address = [{ field: 'items' }, 'items', { field: 'price' }, { field: 'amountMinor' }] as const
    const mapped = updateMapping(mapping, address, { path: '$.price', template: '{{ value * 100 }}' })

    expect(mappingAt(mapped, address)).toEqual({ path: '$.price', template: '{{ value * 100 }}' })
    expect(mappingAt(mapped, [{ field: 'items' }, 'items', { field: 'id' }])).toEqual({ path: '$.id' })

    const cleared = updateMapping(mapped, address, { path: '', template: '' })
    expect(cleared).toEqual(mapping)
  })
})

describe('jsonDiff', () => {
  it('reports leaves that changed, ignoring key order', () => {
    const before = { b: 1, a: { x: 'one', list: [1, 2] }, gone: true }
    const after = { a: { list: [1, 3, 4], x: 'one' }, b: 1, added: null }

    expect(jsonDiff(before, after)).toEqual([
      { kind: 'changed', path: '$.a.list[1]', before: 2, after: 3 },
      { kind: 'added', path: '$.a.list[2]', after: 4 },
      { kind: 'removed', path: '$.gone', before: true },
      { kind: 'added', path: '$.added', after: null },
    ])
    expect(jsonDiff({ a: [1] }, { a: [1] })).toEqual([])
  })
})

describe('operations', () => {
  const result = (operationKey: string, passed: boolean) => ({
    operationKey,
    passed,
    input: null,
    output: null,
    failure: null,
    exchange: null,
    durationMs: 5,
  })
  const run = (revision: number, results: ReturnType<typeof result>[]) => ({
    id: crypto.randomUUID(),
    versionId: crypto.randomUUID(),
    versionNumber: 2,
    definitionRevision: revision,
    kind: 'operation' as const,
    passed: results.every((r) => r.passed),
    startedAt: '2026-12-05T10:00:00+00:00',
    finishedAt: '2026-12-05T10:00:01+00:00',
    results,
  })

  it('keeps the newest result per operation and marks results from older revisions stale', () => {
    const latest = latestResults(
      [run(3, [result('cart.get', false)]), run(2, [result('cart.get', true), result('cart.create', true)])],
      3,
    )

    expect(latest.get('cart.get')).toMatchObject({ result: { passed: false }, stale: false })
    expect(latest.get('cart.create')).toMatchObject({ result: { passed: true }, stale: true })
  })

  it('files problems under the operation their pointer names', () => {
    const version = {
      problems: [
        { location: '/operations/cart.get/response/fields/ref', message: 'Map ref.' },
        { location: '/operations/cart.getAll', message: 'Other.' },
        { location: '/baseUrl', message: 'Bad.' },
      ],
    }

    expect(problemsOf(version as never, 'cart.get').map((p) => p.message)).toEqual(['Map ref.'])
  })
})
