import { describe, expect, it } from 'vitest'
import en from './locales/en.json'
import ka from './locales/ka.json'

function keysOf(value: unknown, prefix = ''): string[] {
  if (typeof value !== 'object' || value === null) return [prefix]
  return Object.entries(value).flatMap(([key, child]) => keysOf(child, prefix ? `${prefix}.${key}` : key))
}

describe('locales', () => {
  it('ka defines exactly the same keys as en', () => {
    expect(keysOf(ka).toSorted()).toEqual(keysOf(en).toSorted())
  })
})
