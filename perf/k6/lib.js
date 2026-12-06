// Shared by the scenarios: the gateway, the agent identity and a JSON call that checks the UCP envelope.
import http from 'k6/http'
import { check } from 'k6'

export const API = __ENV.API_URL || 'http://api:8080'
const PROFILE = __ENV.AGENT_PROFILE_URL || 'http://agent-profile/profiles/load-agent.json'

const headers = {
  'Content-Type': 'application/json',
  'UCP-Agent': `profile="${PROFILE}"`,
}

/** One UCP call; `name` groups the metric so URLs with ids aggregate. */
export function ucp(method, path, body, name) {
  // Every state-changing UCP request carries an Idempotency-Key (the gateway refuses one without); a fresh key
  // per call, since nothing here is a retry.
  const keyed =
    method === 'GET' ? headers : { ...headers, 'Idempotency-Key': `${__VU}-${__ITER}-${Date.now()}-${Math.random()}` }
  const response = http.request(method, `${API}${path}`, body === undefined ? null : JSON.stringify(body), {
    headers: keyed,
    tags: { name },
  })
  const json = response.status >= 200 && response.status < 300 ? response.json() : null
  check(response, {
    [`${name}: 2xx`]: (r) => r.status >= 200 && r.status < 300,
    [`${name}: no error envelope`]: () => json !== null && json.ucp && json.ucp.status !== 'error',
  })
  return json
}

/** p95/p99 per operation, so a slow endpoint cannot hide behind fast ones. */
export function thresholdsFor(names, p95, p99) {
  const t = { checks: ['rate>0.99'], http_req_failed: ['rate<0.01'] }
  for (const n of names) t[`http_req_duration{name:${n}}`] = [`p(95)<${p95}`, `p(99)<${p99}`]
  return t
}
