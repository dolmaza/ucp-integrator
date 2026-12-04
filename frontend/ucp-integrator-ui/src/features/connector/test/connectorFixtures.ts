/**
 * A small, synthetic connector in the shape the gateway returns: v1 is live, v2 is an open draft
 * whose credential isn't stored yet. Shared by the component tests and the Playwright journey, so
 * it imports nothing from the app.
 */

const money = {
  type: 'object',
  properties: { amountMinor: { type: 'integer' }, currency: { type: 'string' } },
  required: ['amountMinor', 'currency'],
}

export const contracts = [
  {
    key: 'catalog.search',
    port: 'catalog',
    required: true,
    changesPlatformState: false,
    resultName: 'catalog_search',
    inputSchema: { type: 'object', properties: { query: { type: 'string' } } },
    outputSchema: {
      type: 'object',
      required: ['items'],
      properties: {
        items: {
          type: 'array',
          items: {
            type: 'object',
            required: ['id', 'title', 'price'],
            properties: { id: { type: 'string' }, title: { type: 'string' }, price: money },
          },
        },
        nextCursor: { type: ['string', 'null'] },
      },
    },
    defaultSampleInput: '{ "query": "", "pageSize": 5 }',
  },
  {
    key: 'cart.create',
    port: 'cart',
    required: true,
    changesPlatformState: true,
    resultName: 'cart_create',
    inputSchema: { type: 'object', properties: { currency: { type: 'string' } } },
    outputSchema: {
      type: 'object',
      required: ['ref', 'currency'],
      properties: { ref: { type: 'string' }, currency: { type: 'string' } },
    },
    defaultSampleInput: '{ "currency": "GEL" }',
  },
]

const errors = [
  { status: '401', code: 'unauthorized', message: '{{ root.message }}' },
  { status: '5xx', code: 'unavailable' },
]

const definition = (titlePath: string | null) => ({
  baseUrl: '${MOCK_SHOP_URL}/api/v1',
  auth: { scheme: 'apiKey', secretRef: 'mock-shop-api-key', headerName: 'X-Api-Key' },
  variables: { currency: 'GEL' },
  paymentPaths: ['cashOnDelivery'],
  operations: {
    'catalog.search': {
      method: 'GET',
      path: '/products',
      query: { q: '{{ input.query }}' },
      response: {
        fields: {
          items: {
            path: '$.data[*]',
            items: {
              fields: {
                id: { path: '$.id' },
                ...(titlePath ? { title: { path: titlePath } } : {}),
                price: {
                  fields: {
                    amountMinor: { path: '$.price', template: '{{ value * 100 | math.round }}' },
                    currency: { template: '{{ vars.currency }}' },
                  },
                },
              },
            },
          },
        },
      },
      errors,
    },
    'cart.create': {
      method: 'POST',
      path: '/carts',
      body: '{ "currency": {{ input.currency | object.to_json }} }',
      response: { fields: { ref: { path: '$.token' }, currency: { path: '$.currency' } } },
      errors,
    },
  },
  timeoutSeconds: 10,
})

const manifest = {
  ports: [
    { port: 'catalog', required: true, level: 'full', operations: ['catalog.search'], missingOperations: [] },
    { port: 'cart', required: true, level: 'partial', operations: ['cart.create'], missingOperations: ['cart.get'] },
  ],
  paymentPaths: ['cashOnDelivery'],
  unsupportedPaymentPaths: [],
  missingRequiredOperations: ['cart.get'],
  isComplete: false,
}

const at = (minute: number) => `2026-12-05T09:${String(minute).padStart(2, '0')}:00+00:00`

export const connector = {
  id: '01a242e0-1d91-785d-82e9-c43edacc4b6d',
  name: 'Mock shop',
  activeVersion: 1,
  openDraftVersion: 2,
  createdAt: at(0),
  versions: [
    {
      number: 2,
      status: 'draft',
      isActive: false,
      basedOn: 1,
      createdAt: at(30),
      updatedAt: at(40),
      testedAt: null,
      publishedAt: null,
    },
    {
      number: 1,
      status: 'published',
      isActive: true,
      basedOn: null,
      createdAt: at(0),
      updatedAt: at(10),
      testedAt: at(9),
      publishedAt: at(10),
    },
  ],
  activeManifest: manifest,
}

const version = (
  number: number,
  status: string,
  revision: number,
  titlePath: string | null,
  missingSecrets: string[],
) => ({
  number,
  status,
  isActive: number === 1,
  basedOn: number === 1 ? null : 1,
  definitionRevision: revision,
  createdAt: at(number === 1 ? 0 : 30),
  updatedAt: at(number === 1 ? 10 : 40),
  testedAt: number === 1 ? at(9) : null,
  publishedAt: number === 1 ? at(10) : null,
  definition: definition(titlePath),
  problems: [],
  manifest,
  missingSecrets,
})

export const versions = {
  1: version(1, 'published', 2, '$.title', []),
  2: version(2, 'draft', 3, null, ['mock-shop-api-key']),
}

/** What the mock shop answered to catalog.search: the sample the mapping editor offers for clicking. */
export const sampleBody = JSON.stringify({
  data: [{ id: 101, name: 'Saperavi 2021', price: 34.5, currency: 'GEL' }],
  meta: { page: 1, total_pages: 1 },
})

const searchResult = (output: unknown) => ({
  operationKey: 'catalog.search',
  passed: true,
  input: { query: '', pageSize: 5 },
  output,
  failure: null,
  exchange: {
    request: {
      method: 'GET',
      url: 'http://mock-shop:8080/api/v1/products?q=',
      headers: { 'X-Api-Key': '••••' },
      body: null,
    },
    response: { status: 200, headers: { 'Content-Type': 'application/json' }, body: sampleBody, bodyTruncated: false },
  },
  durationMs: 42,
})

export const runs = [
  {
    id: '0c8e1d9a-0000-4000-8000-000000000002',
    versionId: '0c8e1d9a-0000-4000-8000-0000000000a2',
    versionNumber: 2,
    definitionRevision: 3,
    kind: 'operation',
    passed: true,
    startedAt: at(41),
    finishedAt: at(41),
    results: [searchResult({ items: [{ id: '101', price: { amountMinor: 3450, currency: 'GEL' } }] })],
  },
  {
    id: '0c8e1d9a-0000-4000-8000-000000000001',
    versionId: '0c8e1d9a-0000-4000-8000-0000000000a2',
    versionNumber: 2,
    definitionRevision: 2,
    kind: 'operation',
    passed: true,
    startedAt: at(35),
    finishedAt: at(35),
    results: [searchResult({ items: [{ id: '101', price: { amountMinor: 3400, currency: 'GEL' } }] })],
  },
]

export const templates = [
  {
    key: 'mock-shop',
    name: 'Mock shop (Generic REST)',
    description: 'The bundled reference shop: every operation and payment path is mapped.',
  },
]
