import { readFileSync, writeFileSync } from 'node:fs'
const log = JSON.parse(readFileSync('capture/scenario.json','utf8'))
const id = log.at(-1).result.id
const body = { jsonrpc:'2.0', id: 99, method:'tools/call', params:{ name:'get_checkout', arguments:{ meta:{ 'ucp-agent':{ profile:'http://agent-profile/profiles/load-agent.json' } }, id } } }
const r = await (await fetch('http://localhost:8080/ucp/mcp',{method:'POST',headers:{'content-type':'application/json',accept:'application/json, text/event-stream'},body:JSON.stringify(body)})).json()
const s = r.result.structuredContent
console.log(s.status, JSON.stringify(s.order), JSON.stringify(s.messages))
log.push({ tool:'get_checkout', args:{ id }, status:200, result:s }); writeFileSync('capture/scenario.json', JSON.stringify(log,null,2))
