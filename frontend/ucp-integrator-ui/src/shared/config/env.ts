import { z } from 'zod'

export const envSchema = z.object({
  // Unset: the local API. Empty (the release image): the page's own origin, where the reverse proxy routes
  // /admin and /health to the API, so one image serves any domain.
  VITE_API_URL: z
    .union([z.url(), z.literal('')])
    .default('http://localhost:8080')
    .transform((url) => url || globalThis.location.origin),
})

export const env = envSchema.parse(import.meta.env)
