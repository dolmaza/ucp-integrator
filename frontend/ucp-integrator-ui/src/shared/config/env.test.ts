import { describe, expect, it } from 'vitest'
import { envSchema } from './env'

describe('envSchema', () => {
  it('defaults to the local API', () => {
    expect(envSchema.parse({}).VITE_API_URL).toBe('http://localhost:8080')
  })

  it('keeps an explicit API URL', () => {
    expect(envSchema.parse({ VITE_API_URL: 'https://api.shop.test' }).VITE_API_URL).toBe('https://api.shop.test')
  })

  it('uses the page origin when built with an empty URL', () => {
    expect(envSchema.parse({ VITE_API_URL: '' }).VITE_API_URL).toBe(globalThis.location.origin)
  })

  it('refuses anything else', () => {
    expect(() => envSchema.parse({ VITE_API_URL: 'not a url' })).toThrow()
  })
})
