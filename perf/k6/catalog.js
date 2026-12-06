// Catalog browsing as an agent does it: searches with varying text and filters, then a lookup of what it found.
//   docker compose -f docker-compose.yml -f perf/docker-compose.perf.yml run --rm k6 run /scripts/catalog.js
// RATE (requests/s of iterations, default 50) and DURATION (default 2m) override the profile.
import { ucp, thresholdsFor } from './lib.js'

const rate = Number(__ENV.RATE || 50)

export const options = {
  scenarios: {
    browse: {
      executor: 'ramping-arrival-rate',
      startRate: Math.ceil(rate / 5),
      timeUnit: '1s',
      preAllocatedVUs: 50,
      maxVUs: 400,
      stages: [
        { target: rate, duration: '30s' },
        { target: rate, duration: __ENV.DURATION || '2m' },
        { target: 0, duration: '10s' },
      ],
    },
  },
  thresholds: thresholdsFor(['catalog.search', 'catalog.lookup'], 300, 800),
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
}

const queries = ['Saperavi', 'wine', 'churchkhela', 'cheese', 'honey', 'Svanetian salt', 'tea', '']

export default function () {
  const query = queries[Math.floor(Math.random() * queries.length)]
  const found = ucp('POST', '/ucp/v1/catalog/search', { query, pagination: { limit: 20 } }, 'catalog.search')
  const ids = ((found && found.products) || []).slice(0, 3).map((p) => p.id)
  if (ids.length > 0) ucp('POST', '/ucp/v1/catalog/lookup', { ids }, 'catalog.lookup')
}
