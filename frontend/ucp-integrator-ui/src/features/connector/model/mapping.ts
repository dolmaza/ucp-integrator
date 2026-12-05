import { parsePath, type Segment } from './jsonPath'

/** How one canonical field is read from the platform's response (the engine's FieldMapping). */
export type FieldMapping = {
  path?: string | null
  template?: string | null
  fields?: Record<string, FieldMapping> | null
  items?: FieldMapping | null
}

/** The slice of JSON Schema the canonical contract uses: inline objects, arrays and nullable unions. */
export type SchemaNode = {
  type?: string | string[]
  properties?: Record<string, SchemaNode>
  items?: SchemaNode
  required?: string[]
}

/** A step from a mapping into a child: a named field, or the per-element mapping of a list. */
export type MappingStep = { field: string } | 'items'
export type MappingAddress = readonly MappingStep[]

export type FieldKind = 'value' | 'object' | 'list'

export type FieldRow = {
  name: string
  address: MappingAddress
  kind: FieldKind
  required: boolean
  mapping: FieldMapping | undefined
  /** Where this field's own path is read from; null when an ancestor's path can't be followed. */
  context: Segment[] | null
  /** For a list of values: the per-element mapping's own row. */
  element?: FieldRow
  children: FieldRow[]
}

function typesOf(schema: SchemaNode): string[] {
  if (Array.isArray(schema.type)) return schema.type
  return schema.type ? [schema.type] : []
}

export function kindOf(schema: SchemaNode): FieldKind {
  const types = typesOf(schema)
  if (types.includes('array')) return 'list'
  if (types.includes('object') && schema.properties) return 'object'
  return 'value'
}

function within(context: Segment[] | null, path: string | null | undefined): Segment[] | null {
  if (context === null) return null
  if (!path) return context
  const segments = parsePath(path)
  return segments === null ? null : [...context, ...segments]
}

/**
 * The editable tree for an operation's output: every field the canonical contract defines, in the
 * contract's order, with whatever the definition maps it to. Unmapped fields are rows too, so the
 * editor shows what is left to map.
 */
export function fieldRows(
  schema: SchemaNode,
  mapping: FieldMapping | undefined,
  address: MappingAddress = [],
  context: Segment[] | null = [],
): FieldRow[] {
  const required = new Set(schema.required ?? [])
  return Object.entries(schema.properties ?? {}).map(([name, child]) => {
    const own = mapping?.fields?.[name] ?? undefined
    return row(name, child, own, [...address, { field: name }], context, required.has(name))
  })
}

function row(
  name: string,
  schema: SchemaNode,
  mapping: FieldMapping | undefined,
  address: MappingAddress,
  context: Segment[] | null,
  required: boolean,
): FieldRow {
  const kind = kindOf(schema)
  const inner = within(context, mapping?.path)
  const base: FieldRow = { name, address, kind, required, mapping, context, children: [] }

  if (kind === 'object') return { ...base, children: fieldRows(schema, mapping, address, inner) }
  if (kind !== 'list' || !schema.items) return base

  const items = mapping?.items ?? undefined
  const itemAddress: MappingAddress = [...address, 'items']
  if (kindOf(schema.items) === 'object') {
    return { ...base, children: fieldRows(schema.items, items, itemAddress, within(inner, items?.path)) }
  }
  return { ...base, element: row(name, schema.items, items, itemAddress, inner, true) }
}

export function mappingAt(root: FieldMapping, address: MappingAddress): FieldMapping | undefined {
  let node: FieldMapping | undefined = root
  for (const step of address) {
    if (!node) return undefined
    node = step === 'items' ? (node.items ?? undefined) : (node.fields?.[step.field] ?? undefined)
  }
  return node
}

function isEmpty(mapping: FieldMapping): boolean {
  return (
    !mapping.path &&
    !mapping.template &&
    (!mapping.fields || Object.keys(mapping.fields).length === 0) &&
    !mapping.items
  )
}

/** Writes `patch` into the mapping at `address`, creating parents and pruning nodes left empty. */
export function updateMapping(root: FieldMapping, address: MappingAddress, patch: Partial<FieldMapping>): FieldMapping {
  const [step, ...remaining] = address
  if (step === undefined) {
    const { path, template, ...rest } = { ...root, ...patch }
    return { ...(path ? { path } : {}), ...(template ? { template } : {}), ...rest }
  }

  if (step === 'items') {
    const child = updateMapping(root.items ?? {}, remaining, patch)
    const next = { ...root, items: isEmpty(child) ? undefined : child }
    if (!next.items) delete next.items
    return next
  }

  const child = updateMapping(root.fields?.[step.field] ?? {}, remaining, patch)
  const fields = Object.entries(root.fields ?? {}).flatMap(([name, mapping]) =>
    name === step.field ? (isEmpty(child) ? [] : [[name, child] as const]) : [[name, mapping] as const],
  )
  if (!(root.fields && step.field in root.fields) && !isEmpty(child)) fields.push([step.field, child])
  const next: FieldMapping = { ...root, fields: Object.fromEntries(fields) }
  if (fields.length === 0) delete next.fields
  return next
}

export function addressKey(address: MappingAddress): string {
  return address.map((step) => (step === 'items' ? '[]' : step.field)).join('.')
}
