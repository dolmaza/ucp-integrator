import { defineConfig } from 'orval'

export default defineConfig({
  api: {
    input: process.env.OPENAPI_URL ?? 'http://localhost:8080/openapi/v1.json',
    output: {
      target: 'src/shared/api/generated/api.ts',
      client: 'fetch',
      mode: 'tags-split',
      override: { mutator: { path: 'src/shared/api/httpClient.ts', name: 'http' } },
    },
  },
})
