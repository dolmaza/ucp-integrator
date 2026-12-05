---
version: 1
slug: "src-features-monitoring"
primary_target: "src/features/monitoring"
related_targets: []
---

# Monitoring: order webhooks (Phase 6)

Mode: Operate. Build path: code-led. Inherits the Checkpoint world (DESIGN.md); no system change.

Audience/job: ops staff (often on a phone) notice order events that never reached an agent and send them again; integration engineers read the last attempt (status, error, endpoint, Webhook-Id) to fix an agent's endpoint. Admins and integrators replay (ManageIntegration); viewers read.

Constraints: en + ka; WCAG 2.2 AA; 44px targets; no horizontal scroll. PLAN §4 places the delivery queue and dead letters in Monitoring; Phase 10 adds its charts above or beside them.

## Direction contract

THESIS: Monitoring opens as the dispatch office's returned-mail tray: the events that gave up come first, each sent again on the spot; the ledger below records every event and where it stands. Refuses the default data grid with a row-actions kebab and the dashboard of tiles.

OWN-WORLD: Paper ground, white ruled sheets, dashed perforation, square corners, navy ink. State only in stamps: Delivered cleared, Pending pending, Dead letter refused. Endpoints, profile URLs, errors and Webhook-Ids in mono; attempts and counts in tabular figures, right-aligned.

STORY: The operator sees how many events gave up, replays each once the agent's endpoint is fixed, filters the ledger by status with its counts, and opens any event to read its last attempt.

FIRST VIEWPORT: Monitoring: heading and lede; Dead letters sheet with its count and one line per event (Order N · created/update n, agent → endpoint host, gave up after N attempts · last answer, Replay primary); then the Deliveries sheet with the status filter (All / Pending / Delivered / Dead letters with counts), the ledger and Newer/Older paging. Delivery record (/monitoring/webhooks/{id}): back link, event name with its stamp, what the state means, Replay for a dead letter; Delivery sheet of facts.

FORM: Checkpoint, extended. seed: none (pinned) "Dead letters on top", "Own route" (mirrors Agents)

FINISH: built, tested with Vitest + MSW, captured at desktop and mobile through Playwright (e2e/monitoring.spec.ts), reviewed.
