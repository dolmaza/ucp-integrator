import { useTranslation } from 'react-i18next'
import { pathOf, type Segment } from '../../model/jsonPath'

type JsonTreeProps = {
  value: unknown
  /** When given, every value is a button that hands its path back: the click-to-map gesture. */
  onPick?: (segments: Segment[]) => void
  label: string
  /** Inside a frame of its own (a disclosure): no border, no inset. */
  bare?: boolean
  className?: string
}

const shownItems = 25

/** A JSON document as an indented, ruled outline; keys in ink, values in their own weight. */
export function JsonTree({ value, onPick, label, bare = false, className = 'max-h-[32rem]' }: JsonTreeProps) {
  return (
    <div
      role="group"
      aria-label={label}
      className={`relative overflow-auto bg-paper font-mono text-xs leading-6 ${bare ? 'px-3 py-2.5' : 'border border-rule-soft px-3 py-2.5'} ${className}`}
    >
      <Node value={value} at={[]} onPick={onPick} />
    </div>
  )
}

function Node({ value, at, onPick }: { value: unknown; at: Segment[]; onPick?: (segments: Segment[]) => void }) {
  const { t } = useTranslation()

  if (Array.isArray(value)) {
    if (value.length === 0) return <Scalar text="[]" at={at} onPick={onPick} />
    return (
      <ul className="border-l border-dashed border-rule pl-3">
        {value.slice(0, shownItems).map((item, index) => (
          <li key={index}>
            <span className="text-ink-muted tabular-nums">[{index}]</span>{' '}
            <Child value={item} at={[...at, index]} onPick={onPick} />
          </li>
        ))}
        {value.length > shownItems && (
          <li className="text-ink-muted">{t('connector.common.moreItems', { count: value.length - shownItems })}</li>
        )}
      </ul>
    )
  }

  if (typeof value === 'object' && value !== null) {
    const entries = Object.entries(value)
    if (entries.length === 0) return <Scalar text="{}" at={at} onPick={onPick} />
    return (
      <ul className={at.length === 0 ? '' : 'border-l border-dashed border-rule pl-3'}>
        {entries.map(([key, child]) => (
          <li key={key}>
            <span className="font-semibold">{key}</span>: <Child value={child} at={[...at, key]} onPick={onPick} />
          </li>
        ))}
      </ul>
    )
  }

  return <Scalar text={JSON.stringify(value) ?? 'undefined'} at={at} onPick={onPick} />
}

function Child({ value, at, onPick }: { value: unknown; at: Segment[]; onPick?: (segments: Segment[]) => void }) {
  const nested = typeof value === 'object' && value !== null
  if (!nested) return <Node value={value} at={at} onPick={onPick} />
  return (
    <>
      {onPick && <PickWhole at={at} onPick={onPick} isList={Array.isArray(value)} />}
      <Node value={value} at={at} onPick={onPick} />
    </>
  )
}

/** Objects and lists can be mapped whole too (a list field takes `$.data[*]`). */
function PickWhole({ at, onPick, isList }: { at: Segment[]; onPick: (segments: Segment[]) => void; isList: boolean }) {
  const { t } = useTranslation()
  const target = isList ? [...at, '*'] : at
  return (
    <button
      type="button"
      onClick={() => onPick(target)}
      aria-label={t('connector.mapping.pick', { path: pathOf(target) })}
      className="min-h-6 px-1 text-ink-muted underline decoration-dotted hover:bg-navy-200 hover:text-navy-950"
    >
      {isList ? t('connector.mapping.pickEach') : t('connector.mapping.pickObject')}
    </button>
  )
}

function Scalar({ text, at, onPick }: { text: string; at: Segment[]; onPick?: (segments: Segment[]) => void }) {
  const { t } = useTranslation()
  const shown = text.length > 80 ? `${text.slice(0, 77)}…` : text
  if (!onPick) return <span className="break-all">{shown}</span>
  return (
    <button
      type="button"
      onClick={() => onPick(at)}
      aria-label={t('connector.mapping.pick', { path: pathOf(at) })}
      title={pathOf(at)}
      className="min-h-6 px-1 text-left break-all text-navy-800 hover:bg-navy-200 hover:text-navy-950"
    >
      {shown}
    </button>
  )
}
