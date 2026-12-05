---
version: 1
slug: "src-features-security"
primary_target: "src/features/security"
related_targets: ["src/app/router.tsx","src/app/shell/navigation.ts"]
---

# Security (Phase 4)

Mode: Operate. Build path: code-led. Inherits the Checkpoint world (DESIGN.md); no system change.

Audience/job: the store's admin decides who may enter (signed requests only or not, what happens to an agent seen for the first time, the default rate limit) and how long finished sessions are kept; integration engineers check and rotate the gateway's response-signing keys. Only Admins edit (ManageSecurity); everyone else reads.

Constraints: en + ka; WCAG 2.2 AA; 44px targets; no horizontal scroll.

Decisions (user, 2026-12-05): data retention lives in this page's policy form.

## Direction contract

THESIS: Security is the checkpoint's standing orders: each rule is a choice with its consequence written beside it, and the signing keys are the post's seals, the active one in use and the retired ones still shown to agents until their grace ends. Refuses a toggle wall of unexplained switches.

OWN-WORLD: Paper ground, white ruled sheets, dashed perforation, square corners, navy ink. Bordered radio cards for each choice, consequence in muted ink. Key ids in mono, wrapping; seal state in stamps: Active cleared, Retiring pending (with the date it leaves the profile), Revoked void.

STORY: The admin reads the orders in force, changes one, and saves; someone else's newer save loads rather than being overwritten. They see which seal signs responses now, rotate it, and withdraw a retired seal early after confirming inline.

FIRST VIEWPORT: heading and lede; Entry rules sheet (Signed requests as two radio cards, New agents as three, then default rate limit and retention days side by side, Save in the sheet foot); Signing keys sheet with Rotate in its head and one line per key.

FORM: Checkpoint, extended. seed: none (pinned) "Security page" (user answer)

FINISH: built, tested with Vitest + MSW, captured at desktop and mobile through Playwright, reviewed.
