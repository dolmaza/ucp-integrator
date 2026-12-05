import { describe, expect, it } from 'vitest'
import { toMajor, toMinor } from './money'
import { blankRate, checkRates, ratesChanged, splitAreas, toDraft, toRates } from './rates'
import { checkProfile } from './settings'

const saved = {
  id: 'tbilisi',
  title: 'Courier, Tbilisi',
  kind: 'delivery' as const,
  priceMinor: 500,
  areas: ['Tbilisi'],
  freeFromMinor: null,
  estimate: null,
  pickupAddress: null,
}

describe('money', () => {
  it.each([
    ['5', 500],
    ['5.5', 550],
    ['5,50', 550],
    [' 12.05 ', 1205],
    ['0', 0],
  ])('reads %s as %i minor units', (text, minor) => expect(toMinor(text)).toBe(minor))

  it.each(['', '-1', '1.234', 'abc', '1e3'])('refuses %s', (text) => expect(toMinor(text)).toBeNull())

  it('writes minor units back with two decimals', () => expect(toMajor(1205)).toBe('12.05'))
})

describe('shipping options', () => {
  it('round-trips a saved option unchanged', () => {
    expect(ratesChanged([toDraft(saved)], [saved])).toBe(false)
    expect(toRates([toDraft(saved)])).toEqual([saved])
  })

  it('splits areas on commas and lines, dropping blanks and repeats', () =>
    expect(splitAreas('Tbilisi, batumi\n Batumi,, ')).toEqual(['Tbilisi', 'batumi']))

  it('gives a new option an id no other option has', () => {
    const first = blankRate('delivery', [])
    expect(blankRate('delivery', [first]).id).toBe('delivery-2')
  })

  it('names what stops each option saving', () => {
    const rate = { ...toDraft(saved), title: ' ', price: '5.555' }
    const twin = toDraft(saved)
    expect(checkRates([rate, twin])).toEqual({
      [rate.key]: { title: 'required', price: 'amount' },
      [twin.key]: { id: 'idTaken' },
    })
  })
})

describe('store profile', () => {
  it('accepts empty links and refuses ones that are not web addresses', () => {
    const draft = {
      revision: 1,
      name: 'Supra',
      currency: 'gel',
      storefrontUrl: '',
      termsUrl: 'supra.ge/terms',
      privacyUrl: 'https://user:pw@supra.ge',
      buyerFields: { contact: 'email' as const, fullName: false, personalId: false, district: false, landmark: false },
    }
    expect(checkProfile(draft)).toEqual({ termsUrl: 'url', privacyUrl: 'url' })
  })
})
