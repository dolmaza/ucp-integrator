/** A step into a JSON document: an object key, an array index, or `*` for "every element". */
export type Segment = string | number

const identifier = /^[A-Za-z_][A-Za-z0-9_]*$/

/** The JSONPath the mapper understands for a node reached by these steps: `$.data[0].name`. */
export function pathOf(segments: readonly Segment[]): string {
  return segments.reduce<string>((path, segment) => {
    if (typeof segment === 'number') return `${path}[${segment}]`
    if (segment === '*') return `${path}[*]`
    return identifier.test(segment) ? `${path}.${segment}` : `${path}['${segment.replaceAll("'", "\\'")}']`
  }, '$')
}

/**
 * Reads the simple paths a mapping is made of (`$`, `$.a.b`, `$.a[*]`, `$.a[0]`, `$['a b']`).
 * Anything richer (filters, recursive descent, slices) returns null: its context can't be followed.
 */
export function parsePath(path: string): Segment[] | null {
  const source = path.trim()
  if (!source.startsWith('$')) return null
  const segments: Segment[] = []
  let rest = source.slice(1)
  const step = /^(?:\.([A-Za-z_][A-Za-z0-9_]*)|\[(\d+)\]|\[\*\]|\['((?:[^'\\]|\\.)*)'\])/

  while (rest.length > 0) {
    const match = step.exec(rest)
    if (!match) return null
    if (match[1] !== undefined) segments.push(match[1])
    else if (match[2] !== undefined) segments.push(Number(match[2]))
    else if (match[3] !== undefined) segments.push(match[3].replaceAll("\\'", "'"))
    else segments.push('*')
    rest = rest.slice(match[0].length)
  }
  return segments
}

/**
 * Turns the path of a clicked value into the path a field needs. Fields are read relative to their
 * context (the node their parent field selected, each element for a list), so a value inside the
 * context becomes relative; a value outside it can only be offered as the absolute path.
 */
export function relativePath(clicked: readonly Segment[], context: readonly Segment[] | null) {
  if (context === null || context.length === 0) return { path: pathOf(clicked), outside: false }
  if (clicked.length < context.length) return { path: pathOf(clicked), outside: true }

  const inside = context.every((step, index) => step === '*' || step === clicked[index])
  return inside
    ? { path: pathOf(clicked.slice(context.length)), outside: false }
    : { path: pathOf(clicked), outside: true }
}
