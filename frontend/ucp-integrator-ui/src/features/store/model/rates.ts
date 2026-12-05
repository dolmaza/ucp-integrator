import type { RateKind, ShippingRate } from '../api/storeApi'
import { toMajor, toMinor } from './money'

/** A shipping option as it is being typed: amounts and areas stay text until saved. */
export type RateDraft = {
  /** Stable React key; the option's own id can be edited. */
  key: string
  id: string
  title: string
  kind: RateKind
  price: string
  freeFrom: string
  areas: string
  estimate: string
  pickupAddress: string
}

export type RateField = 'id' | 'title' | 'price' | 'freeFrom' | 'areas' | 'estimate' | 'pickupAddress'
export type RateProblem = 'required' | 'idFormat' | 'idTaken' | 'amount' | 'tooLong' | 'tooManyAreas'
export type RateProblems = Partial<Record<RateField, RateProblem>>

export const maxRates = 50
const maxText = 200
const maxAreas = 100
const idPattern = /^[a-z0-9_-]{1,64}$/

let keys = 0
const nextKey = () => `rate-${++keys}`

/** Areas as the gateway stores them: trimmed, blanks dropped, a repeat (in any case) keeps its first spelling. */
export function splitAreas(text: string): string[] {
  const seen = new Set<string>()
  return text
    .split(/[,\n]/)
    .map((area) => area.trim())
    .filter((area) => {
      const key = area.toLocaleLowerCase()
      if (!area || seen.has(key)) return false
      seen.add(key)
      return true
    })
}

export function toDraft(rate: ShippingRate): RateDraft {
  return {
    key: nextKey(),
    id: rate.id,
    title: rate.title,
    kind: rate.kind,
    price: toMajor(rate.priceMinor),
    freeFrom: rate.freeFromMinor === null ? '' : toMajor(rate.freeFromMinor),
    areas: rate.areas.join(', '),
    estimate: rate.estimate ?? '',
    pickupAddress: rate.pickupAddress ?? '',
  }
}

/** A new option with an id no other option has, so it can be saved as soon as it has a title and price. */
export function blankRate(kind: RateKind, taken: readonly RateDraft[]): RateDraft {
  let number = 1
  while (taken.some((rate) => rate.id === `${kind}-${number}`)) number++
  return {
    key: nextKey(),
    id: `${kind}-${number}`,
    title: '',
    kind,
    price: '',
    freeFrom: '',
    areas: '',
    estimate: '',
    pickupAddress: '',
  }
}

/** What would stop each option saving, keyed by its draft key; empty when all of them are fine. */
export function checkRates(rates: readonly RateDraft[]): Record<string, RateProblems> {
  const problems: Record<string, RateProblems> = {}
  rates.forEach((rate, index) => {
    const found: RateProblems = {}
    const id = rate.id.trim()
    if (!id) found.id = 'required'
    else if (!idPattern.test(id)) found.id = 'idFormat'
    else if (rates.slice(0, index).some((other) => other.id.trim() === id)) found.id = 'idTaken'

    if (!rate.title.trim()) found.title = 'required'
    else if (rate.title.trim().length > maxText) found.title = 'tooLong'

    if (!rate.price.trim()) found.price = 'required'
    else if (toMinor(rate.price) === null) found.price = 'amount'
    if (rate.freeFrom.trim() && toMinor(rate.freeFrom) === null) found.freeFrom = 'amount'

    const areas = splitAreas(rate.areas)
    if (areas.length > maxAreas) found.areas = 'tooManyAreas'
    else if (areas.some((area) => area.length > maxText)) found.areas = 'tooLong'
    if (rate.estimate.trim().length > maxText) found.estimate = 'tooLong'
    if (rate.pickupAddress.trim().length > maxText) found.pickupAddress = 'tooLong'

    if (Object.keys(found).length > 0) problems[rate.key] = found
  })
  return problems
}

export function toRates(drafts: readonly RateDraft[]): ShippingRate[] {
  return drafts.map((rate) => ({
    id: rate.id.trim(),
    title: rate.title.trim(),
    kind: rate.kind,
    priceMinor: toMinor(rate.price) ?? 0,
    areas: splitAreas(rate.areas),
    freeFromMinor: rate.freeFrom.trim() ? toMinor(rate.freeFrom) : null,
    estimate: rate.estimate.trim() || null,
    pickupAddress: rate.kind === 'pickup' ? rate.pickupAddress.trim() || null : null,
  }))
}

const canonical = (rate: ShippingRate) =>
  JSON.stringify([
    rate.id,
    rate.title,
    rate.kind,
    rate.priceMinor,
    rate.areas,
    rate.freeFromMinor,
    rate.estimate,
    rate.kind === 'pickup' ? rate.pickupAddress : null,
  ])

/** Whether the drafts say something different from what is saved; whitespace and empty fields do not count. */
export const ratesChanged = (drafts: readonly RateDraft[], saved: readonly ShippingRate[]) =>
  JSON.stringify(toRates(drafts).map(canonical)) !== JSON.stringify(saved.map(canonical))
