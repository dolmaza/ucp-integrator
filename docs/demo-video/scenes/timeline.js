// Deterministic timeline: render(t) sets every element from the time t (seconds). No CSS animations,
// so each frame the renderer captures is exact. window.CUES lists sound cues for the audio mix.
'use strict'
const DURATION = 120
const params = new URLSearchParams(location.search)
const NO_LABEL = params.has('nolabel')

const $ = (s, r = document) => r.querySelector(s)
const $$ = (s, r = document) => [...r.querySelectorAll(s)]
const clamp = (x, a = 0, b = 1) => Math.min(b, Math.max(a, x))
const prog = (t, a, d) => clamp((t - a) / d)
const eo = (x) => (x >= 1 ? 1 : 1 - Math.pow(2, -10 * x)) // expo out
const eio = (x) => (x < 0.5 ? 4 * x * x * x : 1 - Math.pow(-2 * x + 2, 3) / 2)
const lerp = (a, b, k) => a + (b - a) * k
const h = (html) => { const d = document.createElement('div'); d.innerHTML = html.trim(); return d.firstElementChild }
const CUES = []
const cue = (t, kind, gain = 1) => CUES.push({ t: +t.toFixed(3), kind, gain })

function setVis(el, o) { el.style.opacity = o; el.style.visibility = o > 0.001 ? 'visible' : 'hidden' }
function rise(el, t, at, dur = 0.6, dy = 18) {
  const k = eo(prog(t, at, dur))
  el.style.opacity = k
  el.style.transform = `translateY(${(1 - k) * dy}px)`
  return k
}
function stamp(el, t, at, rot = -5) {
  const k = prog(t, at, 0.2)
  if (t < at) { el.style.opacity = 0; return }
  const s = 1.9 - 0.9 * eo(k)
  el.style.opacity = clamp(k * 2.5)
  el.style.transform = `rotate(${rot + (1 - eo(k)) * -4}deg) scale(${s})`
}
// a scene is on during any of its windows; 0.35 s fades at the edges
function sceneAlpha(t, windows, fade = 0.35) {
  let o = 0
  for (const [a, b] of windows) {
    if (t < a - 0.0001 || t > b) continue
    const first = a === 0 ? 1 : prog(t, a, fade)
    const last = b === DURATION ? 1 : 1 - prog(t, b - fade, fade)
    o = Math.max(o, Math.min(first, last))
  }
  return o
}

/* ------------------------------------------------------------------ S1 */
const STORES = [
  { n: 'WooCommerce', a: 'GET /wp-json/wc/store/v1/products' },
  { n: 'OpenCart', a: 'index.php?route=api/cart/add' },
  { n: 'CS-Cart', a: 'GET /api.php?_d=products' },
  { n: 'Custom · Next.js', a: 'POST /graphql { cart { … } }' },
  { n: 'Custom · Laravel', a: 'POST /api/v2/basket/items' },
]
const storeY = [350, 480, 610, 740, 870]
STORES.forEach((s, i) => $('#s1-stores').append(h(`<div class="store" style="top:${storeY[i] - 40}px"><div class="st-n">${s.n}</div><div class="st-a">${s.a}</div></div>`)))
// tangled lines: every path takes its own detour, so the bundle crosses itself
const tangle = [[-260, 220], [180, -260], [-120, 300], [260, -200], [-300, 120]]
storeY.forEach((y, i) => {
  const [c1, c2] = tangle[i]
  const p = document.createElementNS('http://www.w3.org/2000/svg', 'path')
  p.setAttribute('d', `M440 660 C ${700} ${660 + c1}, ${1000} ${y + c2}, 1280 ${y}`)
  $('#s1-lines').append(p)
})
const s1Paths = $$('#s1-lines path')
s1Paths.forEach((p) => { const L = p.getTotalLength(); p.style.strokeDasharray = L; p.dataset.len = L })
const s1Stores = $$('#s1-stores .store')
const s1Rows = $$('#s1-stats .ledger-row')
cue(0.15, 'paper', 0.8)
s1Stores.forEach((_, i) => cue(5.2 + i * 0.32, 'tick', 0.6))
s1Rows.forEach((r) => cue(+r.dataset.at, 'tick', 0.9))
cue(16.9, 'stamp')

function renderS1(t) {
  // 0–3.6: the opening line alone, large
  const h1 = $('#s1-h1')
  const shrink = eio(prog(t, 3.4, 0.9))
  h1.style.opacity = eo(prog(t, 0.3, 0.9)) * (1 - prog(t, 11.6, 0.4))
  const fit = Math.min(1, 1640 / h1.scrollWidth) // one line, never wider than the frame
  h1.style.transform = `translate(0, ${lerp(0, -260, shrink)}px) scale(${lerp(fit, Math.min(0.62, fit * 0.72), shrink)})`
  const h2 = $('#s1-h2')
  h2.style.opacity = eo(prog(t, 4.0, 0.7)) * (1 - prog(t, 11.6, 0.4))
  h2.style.transform = `translateY(${(1 - eo(prog(t, 4.0, 0.7))) * 16}px)`
  const dg = $('#s1-diagram')
  dg.style.opacity = prog(t, 4.6, 0.4) * (1 - prog(t, 11.6, 0.4))
  rise($('#s1-agent'), t, 4.7, 0.6)
  s1Stores.forEach((s, i) => rise(s, t, 5.2 + i * 0.32, 0.6, 0))
  s1Stores.forEach((s, i) => { const k = eo(prog(t, 5.2 + i * 0.32, 0.6)); s.style.transform = `translateX(${(1 - k) * 40}px)` })
  s1Paths.forEach((p, i) => { const L = +p.dataset.len; const k = eio(prog(t, 5.6 + i * 0.32, 1.4)); p.style.strokeDashoffset = L * (1 - k) })
  rise($('#s1-tally'), t, 8.6, 0.6)
  // 12–20: the ledger of the market
  const st = $('#s1-stats')
  st.style.opacity = prog(t, 12.0, 0.3) * (1 - prog(t, 19.6, 0.4))
  s1Rows.forEach((r) => rise(r, t, +r.dataset.at, 0.6))
  stamp($('#s1-stamp'), t, 16.9, -4)
  $('.source', st).style.opacity = eo(prog(t, 17.4, 0.6))
}

/* ------------------------------------------------------------------ S2 */
const AGENTS = [{ k: 'agent', n: 'Claude' }, { k: 'agent', n: 'AI აგენტი' }, { k: 'agent', n: 'AI აგენტი' }]
const agentY = [300, 460, 620]
AGENTS.forEach((a, i) => $('#s2-agents').append(h(`<div class="node" style="left:150px;top:${agentY[i] - 50}px;width:250px"><span class="node-k">${a.k}</span><span class="node-t">${a.n}</span></div>`)))
const s2StoreY = [210, 320, 430, 540, 650]
STORES.forEach((s, i) => $('#s2-stores').append(h(`<div class="store" style="left:1370px;width:420px;top:${s2StoreY[i] - 36}px;padding:12px 20px"><div class="st-n" style="font-size:24px">${s.n}</div></div>`)))
const svg2 = $('#s2-lines')
const mk = (d, cls = '') => { const p = document.createElementNS('http://www.w3.org/2000/svg', 'path'); p.setAttribute('d', d); if (cls) p.setAttribute('class', cls); svg2.append(p); const L = p.getTotalLength(); p.style.strokeDasharray = L; p.dataset.len = L; return p }
const inLines = agentY.map((y) => mk(`M400 ${y} C 560 ${y}, 600 450, 750 450`))
const outLines = s2StoreY.map((y) => mk(`M1170 450 C 1260 450, 1260 ${y}, 1370 ${y}`))
const s2Agents = $$('#s2-agents .node'), s2Stores = $$('#s2-stores .store')
$('#s2-l1').style.cssText += 'left:440px;top:700px'
$('#s2-l2').style.cssText += 'left:1100px;top:700px'
cue(20.2, 'paper', 0.6)
cue(24.6, 'stamp')
cue(24.45, 'barrier', 0.8)

function renderS2(t) {
  rise($('#s2-gate'), t, 20.4, 0.7, 24)
  s2Agents.forEach((a, i) => rise(a, t, 21.2 + i * 0.15, 0.6))
  s2Stores.forEach((s, i) => rise(s, t, 21.4 + i * 0.12, 0.6))
  inLines.forEach((p, i) => { const k = eio(prog(t, 21.8 + i * 0.1, 0.9)); p.style.strokeDashoffset = p.dataset.len * (1 - k) })
  outLines.forEach((p, i) => { const k = eio(prog(t, 22.6 + i * 0.08, 0.9)); p.style.strokeDashoffset = p.dataset.len * (1 - k) })
  rise($('#s2-l1'), t, 22.6, 0.5, 0)
  rise($('#s2-l2'), t, 23.4, 0.5, 0)
  // focal moment: the barrier lifts as the stamp lands
  const b = eo(prog(t, 24.45, 0.45))
  const y2 = lerp(13, 5.5, b), x2 = lerp(24, 24, b)
  $('#s2-barrier').setAttribute('d', `M5 13 ${x2} ${y2}`)
  stamp($('#s2-stamp'), t, 24.6, -6)
  rise($('#s2-copy'), t, 25.6, 0.8, 20)
}

/* ------------------------------------------------------------------ real-UI shots */
function buildShots(camEl, capEl, shots) {
  shots.forEach((s) => {
    s.img = h(`<div style="position:absolute;left:0;top:0;opacity:0;transform-origin:0 0"><img src="../assets/ui/${s.src}.png"></div>`)
    ;(s.hl || []).forEach((b) => { b.el = h(`<div class="hl" style="left:${b.x}px;top:${b.y}px;width:${b.w}px;height:${b.h}px"></div>`); s.img.append(b.el) })
    ;(s.stamps || []).forEach((st) => { st.el = h(`<div class="stamp ${st.cls || 'cleared'}" style="left:${st.x}px;top:${st.y}px;font-size:${st.size || 30}px">${st.text}</div>`); s.img.append(st.el); cue(st.at, 'stamp') })
    camEl.append(s.img)
    if (capEl && s.title) {
      s.cap = h(`<div class="cap-item"><h2 class="display-2">${s.title}</h2><p class="lede">${s.lede}</p>${s.tag ? `<div class="tag">${s.tag}</div>` : ''}</div>`)
      capEl.append(s.cap)
    }
    ;(s.hl || []).forEach((b) => cue(b.at, 'tick', 0.5))
  })
}
function renderShots(t, frame, shots) {
  const fw = frame.clientWidth, fh = frame.clientHeight
  shots.forEach((s, i) => {
    const fadeIn = i === 0 ? 1 : prog(t, s.t0, 0.3)
    const on = t >= s.t0 - 0.001 && t <= s.t1 + 0.3
    const o = on ? Math.min(fadeIn, i === shots.length - 1 ? 1 : 1 - prog(t, s.t1, 0.3)) : 0
    s.img.style.opacity = o
    s.img.style.visibility = o > 0 ? 'visible' : 'hidden'
    if (s.cap) { s.cap.style.opacity = o; s.cap.style.transform = `translateY(${(1 - eo(prog(t, s.t0, 0.7))) * 16}px)` }
    if (!on) return
    const k = eio(prog(t, s.t0 + (s.hold || 0.4), s.t1 - s.t0 - (s.hold || 0.4) - 0.2))
    const x = lerp(s.from.x, s.to.x, k), y = lerp(s.from.y, s.to.y, k), w = lerp(s.from.w, s.to.w, k)
    const sc = fw / w
    s.img.style.transform = `scale(${sc}) translate(${-x}px, ${-y}px)`
    ;(s.hl || []).forEach((b) => { b.el.style.opacity = eo(prog(t, b.at, 0.35)); b.el.style.borderWidth = `${3 / sc}px` })
    ;(s.stamps || []).forEach((st) => stamp(st.el, t, st.at, st.rot ?? -5))
  })
}

const S3 = [
  { src: 'connector', t0: 30.0, t1: 35.6, from: { x: 470, y: 40, w: 1300 }, to: { x: 500, y: 420, w: 1190 },
    title: 'დაკავშირება<br>კოდის გარეშე', lede: 'კონექტორი მაღაზიის API-ს UCP-ზე „თარგმნის“. ჯერ ნამდვილ მაღაზიაზე სცდით, მერე ჩართავთ.', tag: 'WooCommerce · Generic REST · ვერსიები',
    hl: [{ x: 842, y: 582, w: 100, h: 432, at: 32.4 }] },
  { src: 'agents', t0: 35.6, t1: 41.0, from: { x: 330, y: 40, w: 1500 }, to: { x: 560, y: 220, w: 1060 },
    title: 'თქვენ წყვეტთ,<br>ვინ შემოვა', lede: 'ყოველი AI აგენტი რეესტრში ფიქსირდება: ზოგს უშვებთ, ზოგს — არა. თითოეულს თავისი ლიმიტი და გასაღები აქვს.', tag: 'აგენტების რეესტრი',
    hl: [{ x: 1030, y: 588, w: 128, h: 120, at: 37.6 }] },
  { src: 'security-signed', t0: 41.0, t1: 46.4, from: { x: 560, y: 60, w: 1450 }, to: { x: 630, y: 290, w: 960 },
    title: 'ყველა მოთხოვნა —<br>ხელმოწერით', lede: 'აგენტი ხელს აწერს ყოველ მოთხოვნას, კარიბჭე — ყოველ პასუხს. ხელმოუწერელ მოთხოვნას კარიბჭე არ უშვებს.', tag: 'RFC 9421 · ES256 · გასაღებების როტაცია',
    hl: [{ x: 655, y: 342, w: 432, h: 142, at: 43.0 }] },
  { src: 'payments', t0: 46.4, t1: 52.0, from: { x: 470, y: 160, w: 1280 }, to: { x: 500, y: 400, w: 1180 },
    title: 'გადახდა —<br>მაღაზიის წესით', lede: 'ფულს ყოველთვის მაღაზია იღებს. აგენტი მხოლოდ იმ საშუალებებს ხედავს, რომლებსაც თქვენ ჩართავთ.', tag: 'hosted page · COD · Google Pay · saved card',
    hl: [{ x: 1372, y: 398, w: 136, h: 274, at: 48.2 }] },
]
buildShots($('#s3-cam'), $('#s3-cap'), S3)
cue(30.1, 'paper', 0.6); cue(35.6, 'slide', 0.5); cue(41.0, 'slide', 0.5); cue(46.4, 'slide', 0.5)

const S5C = [{ src: 'connector', t0: 97.0, t1: 100.0, from: { x: 494, y: 1022, w: 1180 }, to: { x: 494, y: 1016, w: 1170 }, hold: 0 }]
buildShots($('#s5c-cam'), null, S5C)
cue(97.0, 'slide', 0.5)

const S6 = [
  { src: 'audit-checkout', t0: 100.0, t1: 104.5, from: { x: 540, y: 250, w: 1150 }, to: { x: 560, y: 340, w: 1060 },
    title: 'ყველა მოთხოვნა<br>ჩაწერილია', lede: 'აი, ის შეკვეთა — ზუსტად ისე, როგორც Claude-მა გააფორმა: არხით, შედეგით და დროით.', tag: 'აუდიტის ჟურნალი',
    hl: [{ x: 585, y: 752, w: 1005, h: 62, at: 101.9 }] },
  { src: 'audit-detail', t0: 104.5, t1: 107.6, from: { x: 600, y: 3330, w: 980 }, to: { x: 600, y: 4120, w: 980 }, hold: 1.1,
    title: 'პერსონალური მონაცემები დაფარულია', lede: 'სახელი, მისამართი და ტელეფონი ჟურნალში არ ჩანს. ნახვა მხოლოდ ადმინს შეუძლია — და ესეც ჩაიწერება.', tag: '+995 ••• ••• •56',
    stamps: [{ text: 'დაფარულია', x: 1080, y: 3440, at: 105.0, cls: 'pending', size: 34 }] },
  { src: 'monitoring', t0: 107.6, t1: 110.0, from: { x: 550, y: 470, w: 1100 }, to: { x: 560, y: 500, w: 1060 }, hold: 0.1,
    title: 'ყველაფერი თვალწინაა', lede: 'მოთხოვნები, უარები, შეცდომები და დაყოვნება — ერთ ეკრანზე.', tag: 'p95 · 15 მწმ',
    hl: [{ x: 570, y: 606, w: 1030, h: 74, at: 108.4 }] },
]
buildShots($('#s6-cam'), $('#s6-cap'), S6)
cue(100.0, 'paper', 0.6); cue(104.5, 'slide', 0.5); cue(107.6, 'slide', 0.5)

/* ------------------------------------------------------------------ S4 · Claude */
const SPARK = (() => {
  let rays = ''
  const n = 11
  for (let i = 0; i < n; i++) {
    const a = (i / n) * Math.PI * 2 + 0.3, r = i % 2 ? 15 : 18.5
    rays += `<line x1="20" y1="20" x2="${(20 + Math.cos(a) * r).toFixed(2)}" y2="${(20 + Math.sin(a) * r).toFixed(2)}"/>`
  }
  return `<svg class="cl-spark" viewBox="0 0 40 40" stroke="#d97757" stroke-width="4.2" stroke-linecap="round">${rays}</svg>`
})()
const TOOL_ICON = '<svg viewBox="0 0 28 28" fill="none" stroke="currentColor" stroke-width="2.4"><path d="M5 25V9M23 25V9M5 13 24 5.5M2 25h24" stroke-linecap="square"/></svg>'
const REQUEST = 'საჩუქრად მინდა ორი ბოთლი კარგი კახური წითელი და ჩურჩხელა, თბილისში მიტანით. სულგუნიც დაამატე. 100 ლარს არ უნდა გადააჭარბოს.'
const REPLY = 'კი, გააფორმე.'
const tool = (name, args, at) => ({ at, html: `<div class="cl-tool">${TOOL_ICON}<span class="tn">${name}</span><span class="ta">${args}</span><span class="tc">UCP Integrator</span></div>`, cue: 'tick' })
const CHAT = [
  { at: 57.7, html: `<div class="cl-user"><div class="bubble">${REQUEST}</div></div>`, cue: 'send' },
  { at: 58.3, html: `<div class="cl-think">${SPARK}<span>მაღაზიის კატალოგში ვეძებ UCP Integrator-ით…</span></div>` },
  tool('search_catalog', '{"query": "საფერავი"}', 59.0),
  { at: 59.55, html: `<div class="cl-result"><span>საფერავი 2021 · მშრალი წითელი, ქვევრი</span><span class="pr">34.50 ₾</span><span class="strike">39.00 ₾</span></div>` },
  tool('search_catalog', '{"query": "ჩურჩხელა"}', 60.5),
  { at: 61.0, html: `<div class="cl-result"><span>ჩურჩხელა ნიგვზით</span><span class="pr">6.50 ₾</span></div>` },
  tool('lookup_catalog', '{"ids": ["105"]}', 61.9),
  { at: 62.4, html: `<div class="cl-result"><span>სულგუნი 1 კგ</span><span class="pr">22.00 ₾</span><div class="stamp refused" data-stamp="62.9">მარაგში არ არის</div></div>` },
  tool('create_checkout', '{"line_items": [101 × 2, 103 × 1]}', 63.8),
  tool('update_checkout', '{"shipping": "რუსთაველის გამზ. 12, თბილისი"}', 64.9),
  tool('update_checkout', '{"selected_option_id": "courier-tbilisi"}', 66.0),
  { at: 67.2, lines: true, html: `<div class="cl-ai">
      <p>ღვინოც და ჩურჩხელაც ვიპოვე. სულგუნი ახლა <span class="oos">მარაგში არ აქვთ</span>, ამიტომ გამოვტოვე.</p>
      <div class="row"><span>საფერავი 2021 × 2 <span class="muted">· ფასდაკლებით</span></span><span>69.00 ₾</span></div>
      <div class="row"><span>ჩურჩხელა ნიგვზით × 1</span><span>6.50 ₾</span></div>
      <div class="row"><span>კურიერი, თბილისი <span class="muted">· დღეს ან ხვალ</span></span><span>5.00 ₾</span></div>
      <div class="row sum"><span>სულ — ბიუჯეტში ჯდება</span><span>80.50 ₾</span></div>
      <p>გავაფორმო შეკვეთა?</p></div>` },
  { at: 73.9, html: `<div class="cl-user"><div class="bubble">${REPLY}</div></div>`, cue: 'send' },
  tool('complete_checkout', '{"payment": {"handler_id": "hosted_page"}}', 74.6),
  { at: 75.6, lines: true, html: `<div class="cl-ai"><p>შეკვეთა <b>GE-1063</b> გაფორმდა. გადაიხადეთ მაღაზიის დაცულ გვერდზე — ბარათის მონაცემები ჩემამდე არ მოდის.</p></div>` },
  { at: 76.5, html: `<div class="cl-link"><div><div class="lk-t">Mock shop · გადახდა 80.50 ₾</div><div class="lk-u">localhost:5080/pay/1063</div></div><div class="lk-b" id="cl-paybtn">გადახდა</div></div>`, cue: 'tick' },
  tool('get_checkout', '{"id": "chk_01a24ab7…089c9f"}', 92.7),
  { at: 93.4, lines: true, html: `<div class="cl-ai"><p>✓ <b>80.50 ₾</b> გადახდილია. შეკვეთა GE-1063 მზადაა — კურიერი დღეს ან ხვალ მოგიტანთ.</p></div>` },
]
CHAT.forEach((m) => {
  m.el = h(`<div class="cl-msg">${m.html}</div>`)
  m.inner = m.el.firstElementChild
  $('#cl-content').append(m.el)
  if (m.lines) m.parts = [...m.inner.children]
  m.stamps = $$('[data-stamp]', m.el)
  m.stamps.forEach((s) => cue(+s.dataset.stamp, 'stamp', 0.8))
  cue(m.at, m.cue || (m.lines ? 'soft' : 'tick'), m.cue === 'send' ? 0.9 : 0.55)
})
const TYPE1 = { a: 52.9, b: 57.3, text: REQUEST }
const TYPE2 = { a: 72.7, b: 73.6, text: REPLY }
for (const ty of [TYPE1, TYPE2]) {
  const n = [...ty.text].length
  for (let i = 0; i < n; i += 1) if (i % 2 === 0) cue(ty.a + (ty.b - ty.a) * (i / n), 'key', 0.35 + ((i * 7) % 5) / 20)
}

// gateway rail: each MCP call, the connector operations it became, and its outcome
const CALLS = [
  { at: 59.2, tool: 'search_catalog', ops: 'catalog.search', st: '200' },
  { at: 60.7, tool: 'search_catalog', ops: 'catalog.search', st: '200' },
  { at: 62.1, tool: 'lookup_catalog', ops: 'catalog.lookup', st: 'out_of_stock', warn: true },
  { at: 64.0, tool: 'create_checkout', ops: 'cart.create · cart.setLines · cart.setBuyer', st: '201' },
  { at: 65.1, tool: 'update_checkout', ops: 'cart.setShippingAddress · fulfillment.getOptions', st: '200' },
  { at: 66.2, tool: 'update_checkout', ops: 'cart.selectFulfillmentOption', st: '200' },
  { at: 74.8, tool: 'complete_checkout', ops: 'order.placePending · payment.pay', st: 'escalation', warn: true },
  { at: 92.9, tool: 'get_checkout', ops: 'order.get → <b>completed</b>', st: 'paid' },
]
CALLS.forEach((c) => {
  c.el = h(`<div class="call"><span class="c-tool">${c.tool}</span><span class="c-ops">→ ${c.ops}</span><span class="c-st ${c.warn ? 'warn' : ''}">${c.st}</span></div>`)
  $('#rail-calls').append(c.el)
})
const CHECKS = $$('#rail-checks .check')
CHECKS.forEach((c) => cue(+c.dataset.at, 'tick', 0.8))
cue(83.1, 'stamp')
cue(83.9, 'click', 0.9)

$('#cl-hello-spark').innerHTML = SPARK
function renderS4(t) {
  setVis($('#cl-hello'), 1 - prog(t, 57.5, 0.3))
  setVis($('#rail-idle'), (1 - prog(t, 58.9, 0.3)) * prog(t, 52.4, 0.4))
  // composer typing
  let typed = '', caret = false
  for (const ty of [TYPE1, TYPE2]) {
    if (t >= ty.a - 0.4 && t < ty.b + 0.35) {
      const chars = [...ty.text]
      const n = Math.round(chars.length * clamp((t - ty.a) / (ty.b - ty.a)))
      typed = chars.slice(0, n).join('')
      caret = Math.floor(t * 2.2) % 2 === 0 || (t > ty.a && t < ty.b)
    }
  }
  $('#cl-typed').textContent = typed
  $('#cl-caret').style.visibility = caret ? 'visible' : 'hidden'
  $('#cl-ph').style.visibility = typed ? 'hidden' : 'visible'
  $('#cl-send').style.opacity = typed ? 1 : 0.45

  // messages grow in; the view keeps the newest at the bottom
  for (const m of CHAT) {
    if (t < m.at) { m.el.style.display = 'none'; continue }
    m.el.style.display = 'block'
    const k = eo(prog(t, m.at, 0.5))
    if (m.lines) {
      const per = 0.42
      m.parts.forEach((p, i) => {
        const kk = prog(t, m.at + i * per, 0.45)
        p.style.opacity = eo(kk)
        p.style.clipPath = `inset(0 ${(1 - eo(kk)) * 100}% 0 0)`
      })
      m.el.style.height = 'auto'
      m.el.style.opacity = 1
    } else {
      m.el.style.height = 'auto'
      const full = m.el.scrollHeight
      m.el.style.height = `${full * k}px`
      m.el.style.opacity = k
    }
    m.stamps.forEach((s) => stamp(s, t, +s.dataset.stamp, -4))
  }
  const view = $('#cl-view'), content = $('#cl-content')
  const over = Math.max(0, content.scrollHeight - view.clientHeight)
  content.style.transform = `translateY(${-over}px)`

  // rail: calls ledger, then the checks on complete_checkout, then calls again
  const callsO = 1 - prog(t, 77.0, 0.35) + (t >= 92 ? 1 : 0)
  const checksO = t < 92 ? prog(t, 77.3, 0.35) : 0
  setVis($('#rail-calls'), clamp(callsO))
  setVis($('#rail-checks'), checksO)
  let pulse = -1
  CALLS.forEach((c) => {
    c.el.style.display = t >= c.at ? 'grid' : 'none'
    rise(c.el, t, c.at, 0.45, 10)
    if (t >= c.at - 0.6 && t < c.at + 0.2) pulse = (t - (c.at - 0.6)) / 0.8
  })
  const rc = $('#rail-calls')
  const rOver = Math.max(0, rc.scrollHeight - rc.clientHeight)
  ;[...rc.children].forEach((c) => (c.style.transform += ` translateY(${-rOver}px)`))
  const d1 = $('#hl-1 i'), d2 = $('#hl-2 i')
  if (pulse >= 0) {
    const k1 = clamp(pulse / 0.5), k2 = clamp((pulse - 0.5) / 0.5)
    d1.style.opacity = pulse < 0.5 ? 1 : 0; d1.style.left = `calc(${k1 * 100}% - 6px)`
    d2.style.opacity = pulse >= 0.5 ? 1 : 0; d2.style.left = `calc(${k2 * 100}% - 6px)`
  } else { d1.style.opacity = 0; d2.style.opacity = 0 }
  CHECKS.forEach((c) => {
    rise(c, t, +c.dataset.at, 0.45, 10)
    const tk = $('.tick', c)
    const k = prog(t, +c.dataset.at + 0.35, 0.2)
    tk.style.opacity = k; tk.style.transform = `scale(${1.6 - 0.6 * eo(k)})`
  })
  stamp($('#rail-stamp'), t, 83.1, -6)
  setVis($('#demo-label'), NO_LABEL ? 0 : 1)
}

/* ------------------------------------------------------------------ S5 · payment page */
const CARD = '4242 4242 4242 4242', EXP = '12 / 29', CVC = '•••'
for (let i = 0; i < CARD.length; i += 1) cue(85.0 + 1.4 * (i / CARD.length), 'key', 0.4)
for (let i = 0; i < EXP.length; i += 2) cue(86.6 + 0.5 * (i / EXP.length), 'key', 0.4)
for (let i = 0; i < 3; i += 1) cue(87.3 + 0.12 * i, 'key', 0.4)
cue(89.5, 'click', 0.9)
cue(90.55, 'stamp', 1.1)
function typeInto(el, text, t, a, b) {
  const n = Math.round(text.length * clamp((t - a) / (b - a)))
  el.textContent = t >= a ? text.slice(0, n) : ''
  el.classList.toggle('focus', t >= a - 0.2 && t < b + 0.3)
}
function renderS5(t) {
  rise($('#s5-callout'), t, 84.3, 0.8, 18)
  const w = $('#pay-win'); const k = eo(prog(t, 84.0, 0.7))
  w.style.transform = `translateY(${(1 - k) * 30}px)`
  typeInto($('#pw-num'), CARD, t, 85.0, 86.4)
  typeInto($('#pw-exp'), EXP, t, 86.6, 87.1)
  typeInto($('#pw-cvc'), CVC, t, 87.3, 87.6)
  const btn = $('#pw-btn')
  btn.textContent = t >= 89.6 && t < 90.4 ? 'მუშავდება…' : 'გადახდა · 80.50 ₾'
  btn.style.background = t >= 89.5 && t < 89.65 ? 'var(--navy-700)' : ''
  setVis($('#pw-done'), eo(prog(t, 90.4, 0.3)))
  stamp($('#pw-stamp'), t, 90.55, -6)
  setVis($('#demo-label-2'), NO_LABEL ? 0 : 1)
}

/* ------------------------------------------------------------------ S7 */
const s7Rows = $$('#s7-stats .ledger-row')
s7Rows.forEach((r) => cue(+r.dataset.at, 'stamp', 0.6))
cue(116.6, 'paper', 0.7)
cue(117.3, 'barrier', 0.9)
function renderS7(t) {
  rise($('#s7-h'), t, 110.3, 0.8, 20)
  s7Rows.forEach((r) => rise(r, t, +r.dataset.at, 0.6))
  const e = $('#s7-end')
  const k = eio(prog(t, 116.4, 0.7))
  e.style.opacity = k > 0 ? 1 : 0
  e.style.clipPath = `inset(${(1 - k) * 100}% 0 0 0)`
  rise($('.wordmark', e), t, 116.9, 0.7, 14)
  rise($('.tagline', e), t, 117.6, 0.7, 12)
  rise($('.proto', e), t, 118.1, 0.7, 10)
  const b = eo(prog(t, 117.3, 0.5))
  $('#s7-barrier').setAttribute('d', `M5 13 24 ${lerp(13, 5.5, b)}`)
}

/* ------------------------------------------------------------------ cursor */
const cursor = h(`<svg id="cursor" width="34" height="40" viewBox="0 0 17 20" style="position:absolute;left:0;top:0;z-index:50;pointer-events:none;filter:drop-shadow(0 2px 3px rgba(0,0,0,.3))"><path d="M1 1 L1 15.5 L4.8 12 L7.4 18 L10 16.8 L7.4 11 L12.5 11 Z" fill="#111" stroke="#fff" stroke-width="1.2" stroke-linejoin="round"/></svg>`)
$('#stage').append(cursor)
function center(el) { const r = el.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2] }
function renderCursor(t) {
  let pos = null, press = 0
  if (t >= 81.6 && t < 84.0) {
    const btn = document.getElementById('cl-paybtn')
    if (btn) { const [x, y] = center(btn); const k = eio(prog(t, 81.8, 1.4)); pos = [lerp(760, x, k), lerp(980, y, k)]; press = t >= 83.85 && t < 84 ? 1 : 0 }
  } else if (t >= 88.4 && t < 90.4) {
    const [x, y] = center($('#pw-btn')); const k = eio(prog(t, 88.5, 0.9)); pos = [lerp(1660, x + 60, k), lerp(980, y, k)]; press = t >= 89.5 && t < 89.65 ? 1 : 0
  }
  cursor.style.display = pos ? 'block' : 'none'
  if (pos) cursor.style.transform = `translate(${pos[0] - 4}px, ${pos[1] - 2}px) scale(${press ? 0.88 : 1})`
}

/* ------------------------------------------------------------------ master */
const SCENES = [
  { el: $('#s1'), win: [[0, 20.0]], fn: renderS1 },
  { el: $('#s2'), win: [[20.0, 30.0]], fn: renderS2 },
  { el: $('#s3'), win: [[30.0, 52.0]], fn: (t) => { renderShots(t, $('#s3-frame'), S3); $('#s3-chapter').style.opacity = 1 } },
  { el: $('#s4'), win: [[52.0, 84.0], [92.0, 97.0]], fn: renderS4 },
  { el: $('#s5'), win: [[84.0, 92.0]], fn: renderS5 },
  { el: $('#s5c'), win: [[97.0, 100.0]], fn: (t) => { renderShots(t, $('#s5c-frame'), S5C); rise($('#s5c-cap'), t, 97.2, 0.6, 14) } },
  { el: $('#s6'), win: [[100.0, 110.0]], fn: (t) => renderShots(t, $('#s6-frame'), S6) },
  { el: $('#s7'), win: [[110.0, DURATION]], fn: renderS7 },
]
cue(52.0, 'slide', 0.6); cue(84.0, 'slide', 0.6); cue(92.0, 'slide', 0.6); cue(110.0, 'paper', 0.6)
$('#s5c-cap').style.cssText = 'top:110px;bottom:auto;width:1500px'

function render(t) {
  for (const s of SCENES) {
    const o = sceneAlpha(t, s.win)
    setVis(s.el, o)
    if (o > 0) s.fn(t)
  }
  renderCursor(t)
}
window.render = render
window.DURATION = DURATION
window.CUES = CUES.sort((a, b) => a.t - b.t)
window.READY = Promise.all([document.fonts.ready, ...$$('img').map((i) => i.decode().catch(() => {}))]).then(() => { render(0); return true })
if (params.has('t')) window.READY.then(() => render(+params.get('t')))




