---
version: 1
slug: "src-features-monitoring"
primary_target: "src/features/monitoring"
related_targets: ["src/app/router.tsx"]
---

# Monitoring: order webhooks (Phase 6) and the gateway's traffic (Phase 10)

Mode: Operate. Build path: code-led. Inherits the Checkpoint world (DESIGN.md); no system change.

Audience/job: ops staff (often on a phone) notice order events that never reached an agent and send them again, and read whether agents are being served: how much traffic, how much failed, how slow, how far checkouts get, and whether the store's platform is answering. Integration engineers read the per-operation and per-connector-operation tables to find what is failing, then jump to the audit log. Admins and integrators replay (ManageIntegration); viewers read.

Constraints: en + ka; WCAG 2.2 AA; 44px targets; no horizontal scroll. Charts are hand-drawn SVG (no chart library); every figure is also in a table view. Data from GET /admin/monitoring/summary?window=1h|24h|7d (ADR-0018).

## Direction contract

THESIS: Monitoring is the post's day book: the returned-mail tray first (dead letters, act on them), then the tally of the window (calls, refusals, failures, latency, read as one ruled totals line, not a row of hero tiles), the traffic drawn as a ledger of columns, the checkout funnel as ruled bars that shorten stage by stage, and the platform's answer per connector operation. Refuses the tile-grid dashboard with sparklines and donut charts.

OWN-WORLD: Paper ground, white ruled sheets, dashed perforation, square corners, navy ink. Volume in navy; agent rejections in navy-300 with a 45° hatch; gateway failures in refused red (a verdict). Figures tabular and right-aligned; operations and hosts in mono. State only in stamps.

STORY: The operator picks the window (1h / 24h / 7d, kept in the URL), reads the totals line, hovers or focuses a column for its counts, sees where checkouts drop off and which mandate reasons refuse them, sorts out which operation or agent fails, sees the platform's failing operations stamped, and follows any row to the audit log filtered to it.

FIRST VIEWPORT: Heading and lede; Dead letters sheet; then the window switch above the Traffic sheet: totals line (Calls · Refused · Rejected · Failed · p50 · p95), stacked column chart with legend, p95 line beneath. Below: Checkout (funnel + mandate rejections), Breakdown (operation / agent / transport switch, table), Platform (connector operations table), then the Deliveries ledger.

FORM: Checkpoint, extended. seed: none (pinned) "Dead letters on top", "Own route" (mirrors Agents), "charts above or beside them" (PLAN Phase 10)

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
