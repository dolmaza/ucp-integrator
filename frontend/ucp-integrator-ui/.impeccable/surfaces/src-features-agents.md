---
version: 1
slug: "src-features-agents"
primary_target: "src/features/agents"
related_targets: ["src/app/router.tsx","src/app/shell/navigation.ts"]
---

# Agents (Phase 4)

Mode: Operate. Build path: code-led. Inherits the Checkpoint world (DESIGN.md); no system change.

Audience/job: ops staff (often on a phone) clear the agents waiting at the gate: approve or deny in one tap. Integration engineers register partner platforms, give an agent its own rate limit, and issue or revoke API keys. Admins and integrators edit (ManageIntegration); viewers read.

Constraints: en + ka; WCAG 2.2 AA; 44px targets; no horizontal scroll; an API key secret is shown once and never again.

Decisions (user, 2026-12-05): pending agents as a queue sheet on top of the registry; agent detail on its own route /agents/{id}.

## Direction contract

THESIS: The agents page is the checkpoint's arrivals hall: who is waiting at the gate comes first and is cleared or turned away on the spot; the registry below is the ledger of everyone who has passed. Refuses the default data grid with a row-actions kebab.

OWN-WORLD: Paper ground, white ruled sheets, dashed perforation, square corners, navy ink. Status only in stamps: Allowed cleared, Waiting pending, Denied refused. Profile URLs, key prefixes and secrets in mono; limits and counts in tabular figures, right-aligned. The one navy slip: a freshly issued API key printed white-on-navy like a ticket, shown once.

STORY: The operator sees how many agents wait, decides each with the evidence beside it (profile host, first seen, how it authenticated), then finds any agent in the ledger and opens its record to rename it, set its limit, or issue and revoke keys. Revoking asks inline, never in a modal.

FIRST VIEWPORT: Agents: heading and lede; Waiting at the gate sheet with its count and one line per agent (name, host in mono, first seen, Approve primary + Deny secondary); then the Registry sheet with Register agent in its head. Agent record: back link, name with its stamp, profile URL; Approve/Deny; Record sheet (name, rate limit); API keys sheet with the issue form.

FORM: Checkpoint, extended. seed: none (pinned) "Queue on top", "Own route" (user answers)

FINISH: built, tested with Vitest + MSW, captured at desktop and mobile through Playwright, reviewed.
