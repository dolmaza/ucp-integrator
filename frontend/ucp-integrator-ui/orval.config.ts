import { defineConfig } from 'orval'

// Generates Zod schemas (and their inferred types) for the backend contract. Requests go through the
// hand-written client in shared/api because it owns the access token and the refresh rotation.
export default defineConfig({
  api: {
    input: process.env.OPENAPI_URL ?? 'http://localhost:8080/openapi/v1.json',
    output: {
      target: 'src/shared/api/generated/contract.zod.ts',
      client: 'zod',
      mode: 'single',
      prettier: true,
      // .NET serialises DateTimeOffset with an explicit offset (+00:00), not a trailing Z.
      override: { zod: { dateTimeOptions: { offset: true } } },
    },
  },
})
