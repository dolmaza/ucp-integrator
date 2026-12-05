import { Braces } from 'lucide-react'
import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { parsePath, pathOf, relativePath, type Segment } from '../../model/jsonPath'
import {
  addressKey,
  fieldRows,
  updateMapping,
  type FieldMapping,
  type FieldRow,
  type MappingAddress,
  type SchemaNode,
} from '../../model/mapping'
import { JsonTree } from '../parts/JsonTree'
import { Sheet } from '@/components/Sheet'
import { sectionId } from './sections'

type MappingEditorProps = {
  schema: SchemaNode
  response: FieldMapping
  onChange: (response: FieldMapping) => void
  readOnly: boolean
  /** The platform's last response body for this operation, when a test has recorded one. */
  sample: unknown
}

type Target = { address: MappingAddress; context: Segment[] | null; name: string }

/**
 * The response side of an operation: each canonical field and the JSONPath (and optional template)
 * it is read from. Focus a field, then click a value in the sample response to map it.
 */
export function MappingEditor({ schema, response, onChange, readOnly, sample }: MappingEditorProps) {
  const { t } = useTranslation()
  const [target, setTarget] = useState<Target | null>(null)
  const [announcement, setAnnouncement] = useState('')
  const rootContext = response.path ? parsePath(response.path) : []
  const rows = fieldRows(schema, response, [], rootContext)
  const counts = countMapped(rows)

  const update = (address: MappingAddress, patch: Partial<FieldMapping>) =>
    onChange(updateMapping(response, address, patch))

  function pick(segments: Segment[]) {
    if (!target) {
      setAnnouncement(t('connector.mapping.pickFirst'))
      return
    }
    const { path, outside } = relativePath(segments, target.context)
    update(target.address, { path })
    setAnnouncement(
      outside
        ? t('connector.mapping.pickedOutside', { name: target.name, path })
        : t('connector.mapping.picked', { name: target.name, path }),
    )
  }

  return (
    <Sheet
      flush
      id={sectionId('mapping')}
      level={3}
      title={t('connector.mapping.title')}
      intro={t(readOnly ? 'connector.mapping.introReadOnly' : 'connector.mapping.intro')}
      actions={
        <span className="text-sm text-ink-muted tabular-nums">
          {t('connector.mapping.count', { mapped: counts.mapped, total: counts.total })}
        </span>
      }
    >
      <div className="grid gap-x-6 gap-y-5 px-5 py-5 sm:px-6 xl:grid-cols-[minmax(0,1fr)_minmax(0,22rem)] 2xl:grid-cols-[minmax(0,3fr)_minmax(0,2fr)]">
        <div className="flex min-w-0 flex-col gap-4">
          <PathField
            label={t('connector.mapping.root')}
            hint={t('connector.mapping.rootHint')}
            value={response.path ?? ''}
            readOnly={readOnly}
            active={target !== null && target.address.length === 0}
            onFocus={() => setTarget({ address: [], context: [], name: t('connector.mapping.root') })}
            onChange={(path) => update([], { path })}
          />
          <ul className="flex flex-col border-t border-rule-soft">
            {rows.map((row) => (
              <MappingRow
                key={addressKey(row.address)}
                row={row}
                readOnly={readOnly}
                target={target}
                onTarget={setTarget}
                onChange={update}
              />
            ))}
          </ul>
        </div>

        <div className="flex min-w-0 flex-col gap-2 xl:sticky xl:top-52 xl:self-start">
          <h4 className="text-sm font-bold">{t('connector.mapping.sample')}</h4>
          {sample === undefined ? (
            <p className="border border-dashed border-rule px-3 py-3 text-sm text-pretty text-ink-muted">
              {t('connector.mapping.noSample')}
            </p>
          ) : (
            <>
              <p className="text-xs text-pretty text-ink-muted">
                {readOnly
                  ? t('connector.mapping.sampleReadOnly')
                  : target
                    ? t('connector.mapping.sampleTarget', { name: target.name })
                    : t('connector.mapping.sampleHint')}
              </p>
              <JsonTree
                value={sample}
                label={t('connector.mapping.sample')}
                onPick={readOnly ? undefined : pick}
                className="max-h-[32rem] xl:max-h-[calc(100dvh-20rem)]"
              />
            </>
          )}
          <p role="status" className="text-sm font-semibold text-pretty">
            {announcement}
          </p>
        </div>
      </div>
    </Sheet>
  )
}

function countMapped(rows: readonly FieldRow[]): { mapped: number; total: number } {
  return rows.reduce(
    (sum, row) => {
      if (row.children.length > 0 && row.kind !== 'value') {
        const inner = countMapped(row.children)
        return { mapped: sum.mapped + inner.mapped, total: sum.total + inner.total }
      }
      const mapping = row.element?.mapping ?? row.mapping
      const mapped = Boolean(row.mapping?.path || row.mapping?.template || mapping?.path || mapping?.template)
      return { mapped: sum.mapped + (mapped ? 1 : 0), total: sum.total + 1 }
    },
    { mapped: 0, total: 0 },
  )
}

type MappingRowProps = {
  row: FieldRow
  readOnly: boolean
  target: Target | null
  onTarget: (target: Target) => void
  onChange: (address: MappingAddress, patch: Partial<FieldMapping>) => void
}

function MappingRow({ row, readOnly, target, onTarget, onChange }: MappingRowProps) {
  const { t } = useTranslation()
  const [showTemplate, setShowTemplate] = useState(Boolean(row.mapping?.template))
  const key = addressKey(row.address)
  const isTarget = (address: MappingAddress) => target !== null && addressKey(target.address) === addressKey(address)
  const contextLabel = row.context === null ? null : row.context.length > 0 ? pathOf(row.context) : null

  return (
    <li className="border-b border-rule-soft py-3 last:border-0">
      <div className="flex flex-wrap items-baseline gap-x-2 gap-y-1">
        <span className="font-mono text-sm font-semibold">{row.name}</span>
        {row.required && <span className="text-xs text-refused">{t('connector.mapping.required')}</span>}
        <span className="text-xs text-ink-muted">{t(`connector.mapping.kind.${row.kind}`)}</span>
        {contextLabel && (
          <span className="font-mono text-xs text-ink-muted">
            {t('connector.mapping.within', { path: contextLabel })}
          </span>
        )}
      </div>

      <div className="mt-2 flex items-end gap-2">
        <PathField
          className="flex-1"
          label={t('connector.mapping.pathFor', { name: row.name })}
          visuallyHiddenLabel
          value={row.mapping?.path ?? ''}
          placeholder={
            row.kind === 'list'
              ? '$.items[*]'
              : row.kind === 'object'
                ? t('connector.mapping.objectPlaceholder')
                : '$.field'
          }
          readOnly={readOnly}
          active={isTarget(row.address)}
          onFocus={() => onTarget({ address: row.address, context: row.context, name: row.name })}
          onChange={(path) => onChange(row.address, { path })}
        />
        {row.kind === 'value' && !readOnly && (
          <button
            type="button"
            aria-expanded={showTemplate}
            aria-label={t('connector.mapping.templateFor', { name: row.name })}
            onClick={() => setShowTemplate((open) => !open)}
            className={`grid size-11 shrink-0 place-items-center border ${showTemplate ? 'border-navy-900 bg-paper' : 'border-rule hover:border-navy-700'}`}
          >
            <Braces aria-hidden className="size-4" strokeWidth={2} />
          </button>
        )}
      </div>
      {row.kind === 'value' && (showTemplate || (readOnly && row.mapping?.template)) && (
        <div className="mt-2 flex gap-2">
          <input
            aria-label={t('connector.mapping.templateFor', { name: row.name })}
            value={row.mapping?.template ?? ''}
            readOnly={readOnly}
            spellCheck={false}
            placeholder="{{ value }}"
            onChange={(event) => onChange(row.address, { template: event.target.value })}
            className="min-h-11 w-full min-w-0 border border-rule bg-sheet px-3 font-mono text-sm outline-none hover:border-navy-700 focus:border-navy-900 read-only:bg-paper"
          />
          {/* Keeps the template's right edge on the path's, beside the template button above. */}
          {!readOnly && <span aria-hidden className="w-11 shrink-0" />}
        </div>
      )}

      {row.element && (
        <div className="mt-3 border-l border-dashed border-rule pl-4">
          <PathField
            label={t('connector.mapping.eachItem', { name: row.name })}
            value={row.element.mapping?.path ?? ''}
            placeholder="$"
            readOnly={readOnly}
            active={isTarget(row.element.address)}
            onFocus={() =>
              row.element &&
              onTarget({
                address: row.element.address,
                context: row.element.context,
                name: t('connector.mapping.eachItem', { name: row.name }),
              })
            }
            onChange={(path) => row.element && onChange(row.element.address, { path })}
          />
        </div>
      )}

      {row.children.length > 0 && (
        <ul
          className="mt-3 border-l border-dashed border-rule pl-4"
          aria-label={t('connector.mapping.fieldsOf', { name: row.name })}
        >
          {row.children.map((child) => (
            <MappingRow
              key={`${key}/${addressKey(child.address)}`}
              row={child}
              readOnly={readOnly}
              target={target}
              onTarget={onTarget}
              onChange={onChange}
            />
          ))}
        </ul>
      )}
    </li>
  )
}

type PathFieldProps = {
  label: string
  hint?: string
  value: string
  placeholder?: string
  readOnly: boolean
  active: boolean
  visuallyHiddenLabel?: boolean
  className?: string
  onFocus: () => void
  onChange: (value: string) => void
}

function PathField({
  label,
  hint,
  value,
  placeholder,
  readOnly,
  active,
  visuallyHiddenLabel,
  className = '',
  onFocus,
  onChange,
}: PathFieldProps) {
  return (
    <label className={`flex min-w-0 flex-col gap-1.5 ${className}`}>
      <span className={visuallyHiddenLabel ? 'sr-only' : 'text-sm font-semibold'}>{label}</span>
      <input
        value={value}
        placeholder={placeholder}
        readOnly={readOnly}
        spellCheck={false}
        autoComplete="off"
        onFocus={onFocus}
        onChange={(event) => onChange(event.target.value)}
        className={`min-h-11 w-full min-w-0 border px-3 font-mono text-sm outline-none transition-colors duration-150 read-only:bg-paper ${
          active ? 'border-navy-900 bg-navy-200/30' : 'border-rule bg-sheet hover:border-navy-700 focus:border-navy-900'
        }`}
      />
      {hint && <span className="text-xs text-pretty text-ink-muted">{hint}</span>}
    </label>
  )
}
