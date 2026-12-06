# UCP Integrator — 2-minute demo video (ka)

A hackathon pitch video, Georgian on-screen text, no voice-over. Rendered from code so it can be re-cut.

| File | What |
|---|---|
| [`ucp-integrator-demo-ka.mp4`](ucp-integrator-demo-ka.mp4) | Published Georgian demo video (committed) |
| `out/ucp-integrator-demo.mp4` | Local re-render output with the „სადემონსტრაციო სცენარი“ label |
| `out/ucp-integrator-demo-nolabel.mp4` | the same cut without that label |
| `out/poster.png` | poster frame (the gateway scene) |
| `out/sfx.wav` | the effects track on its own |
| `out/music.wav` | the synthesised music bed (no licence needed) |
| `../images/readme-*.png` | English slides for the root README: problem, solution, how it works |

## Storyline

| Time | Scene | Source |
|---|---|---|
| 0:00–0:20 | The problem: one agent, five store dialects; Georgian market figures | `docs/research/georgia-ecommerce-market/REPORT.md` |
| 0:20–0:30 | The gateway: one protocol in, connectors out; the barrier lifts | logo mark from `Wordmark.tsx` |
| 0:30–0:52 | Connector, agent registry, signed requests, payment paths | real admin UI (ka), `assets/ui/*.png` |
| 0:52–1:17 | Claude: the shopper's request, MCP tool calls, sulguni out of stock, total 80.50 ₾ | staged chat; every value from the real run in `capture/scenario.json` |
| 1:17–1:24 | Gateway checks on `complete_checkout` | product capabilities (ADR-0004/0007/0012/0013) |
| 1:24–1:32 | The store's payment page, card never reaches the agent | real order GE-1063, paid through the mock shop's `/pay/1063` |
| 1:32–1:40 | Paid confirmation; the four payment paths | staged chat + real connector screen |
| 1:40–1:50 | Audit log of the same checkout, PII masked; monitoring | real admin UI |
| 1:50–2:00 | Impact: ~2,000 WooCommerce stores, ~85% coverage with planned connectors, 0 card data to agents | market report |

The Claude chat is a reconstruction (labelled in the default cut). The calls behind it are real: `capture/run-scenario.mjs`
ran search → lookup → create/update/complete checkout over the gateway's MCP endpoint, and the order was paid on the
mock shop's hosted page, so the audit and monitoring screens show that exact checkout.

## Re-render

```bash
cd docs/demo-video
npm install                                  # playwright + ffmpeg-static
npx playwright install chromium
node render/stills.mjs 26 63 88              # review single frames → out/stills/
node render/audio.mjs                        # effects track from the timeline's cues
node render/render.mjs                       # → out/ucp-integrator-demo.mp4 (~5 min)
node render/render.mjs --nolabel
node render/music.mjs                        # composes the soft music bed → out/music.wav
node render/render.mjs --music out/music.wav   # mixes it under the effects (any mp3/wav works)
node render/slides.mjs                       # README slides → docs/images/readme-*.png (from slides/slides.html)
```

Re-capturing the UI needs the local stack (`docker compose up -d`, plus the perf `agent-profile` service for the
scenario run): `node capture/run-scenario.mjs`, `node capture/pay.mjs`, `node capture/final.mjs`, then
`node capture/capture-shots.mjs`. Each scenario run places a real order in the mock shop.

Everything is driven by `scenes/timeline.js`: `render(t)` sets every element from the time `t`, so a frame is exact
and repeatable. Copy lives in `scenes/index.html` and in the `CHAT`/`CALLS`/`S3`/`S6` tables of the timeline.
