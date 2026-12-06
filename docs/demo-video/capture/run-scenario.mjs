// Drives the demo scenario for real against the local gateway over MCP, as Claude would:
// search -> sulguni lookup (out of stock) -> create checkout -> address -> delivery option -> complete (hosted page).
// Saves every tool result to capture/scenario.json so the staged Claude chat shows real ids, prices and links.
import { writeFileSync } from 'node:fs'
import { randomUUID } from 'node:crypto'

const MCP = 'http://localhost:8080/ucp/mcp'
const PROFILE = 'http://agent-profile/profiles/load-agent.json'
let id = 0
const log = []

async function tool(name, args, idem = false) {
  const meta = { 'ucp-agent': { profile: PROFILE } }
  if (idem) meta['idempotency-key'] = randomUUID()
  const body = { jsonrpc: '2.0', id: ++id, method: 'tools/call', params: { name, arguments: { meta, ...args } } }
  const res = await fetch(MCP, { method: 'POST', headers: { 'content-type': 'application/json', accept: 'application/json, text/event-stream' }, body: JSON.stringify(body) })
  const json = await res.json()
  const out = json.result?.structuredContent ?? json.error
  log.push({ tool: name, args, status: res.status, result: out })
  console.log(name, res.status, JSON.stringify(out).slice(0, 300))
  return out
}

const address = { first_name: 'ნინო', last_name: 'ბერიძე', street_address: 'რუსთაველის გამზ. 12', address_locality: 'Tbilisi', address_country: 'GE', phone_number: '+995555123456', district: 'მთაწმინდა' }
const buyer = { email: 'nino.beridze@example.ge', first_name: 'ნინო', last_name: 'ბერიძე' }
const lines = [{ item: { id: '101' }, quantity: 2 }, { item: { id: '103' }, quantity: 1 }]

await tool('search_catalog', { catalog: { query: 'საფერავი', context: { language: 'ka' }, pagination: { limit: 5 } } })
await tool('search_catalog', { catalog: { query: 'ჩურჩხელა', context: { language: 'ka' }, pagination: { limit: 3 } } })
await tool('lookup_catalog', { catalog: { ids: ['105'], context: { language: 'ka' } } })
const created = await tool('create_checkout', { checkout: { line_items: lines, buyer } })
const cid = created.id
const shipping = (option) => ({ methods: [{ type: 'shipping', destinations: [address], groups: option ? [{ selected_option_id: option }] : undefined }] })
const addressed = await tool('update_checkout', { id: cid, checkout: { line_items: lines, buyer, fulfillment: shipping() } })
const option = addressed.fulfillment?.methods?.[0]?.groups?.[0]?.options?.[0]?.id
await tool('update_checkout', { id: cid, checkout: { line_items: lines, buyer, fulfillment: shipping(option) } })
const pay = { payment: { instruments: [{ id: 'instr_1', handler_id: 'hosted_page', type: 'offsite' }] }, risk_signals: {} }
await tool('complete_checkout', { id: cid, checkout: pay }, true)
await tool('get_checkout', { id: cid })

writeFileSync(new URL('./scenario.json', import.meta.url), JSON.stringify(log, null, 2))

