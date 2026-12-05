---
version: 1
slug: "src-features-identity"
primary_target: "src/features/identity"
related_targets: ["src/app/router.tsx","src/app/shell/navigation.ts"]
---

# Identity (Phase 7)

Mode: Operate. Build path: code-led. Inherits the Checkpoint world (DESIGN.md); no system change. Companion surface: the shopper-facing hosted sign-in pages served by the API (`backend/.../Api/Linking`), same world, store name first (user answer 2026-12-05).

Audience/job: the store's admin decides whether agents may link shoppers' store accounts (OAuth + SMS code), sets up Brevo SMS, registers each agent's OAuth client, and sees and ends linked identities. Only Admins edit (ManageIdentityLinking); everyone else reads.

Constraints: en + ka; WCAG 2.2 AA; 44px targets; no horizontal scroll; phone numbers only masked; a client secret is shown once.

Decisions (user, 2026-12-05): admins register OAuth clients, each bound to one approved agent; hosted pages lead with the store's name.

## Direction contract

THESIS: Identity linking is the post's passport desk: before it opens, a checklist of what must be in place, each line stamped; then the passes it has issued (agent clients) and the travellers who hold one (linked shoppers). Refuses an OAuth settings dump of unexplained fields.

OWN-WORLD: Paper ground, white ruled sheets, dashed perforation, square corners, navy ink. Readiness as a ruled checklist with a stamp per line (Ready cleared, Missing void) and one verdict stamp in the sheet head (Offered cleared / Closed void). Secrets on the navy slip. Phones masked in tabular figures; redirect URIs and client ids in mono.

STORY: The admin sees why linking is or is not offered, fixes the missing line (sender, SMS key, switch), texts themselves a test, registers an agent's client and copies its secret once, and unlinks a shopper after confirming inline.

FIRST VIEWPORT: heading and lede; Readiness sheet (verdict stamp in head; four checklist rows; saved addresses / saved cards as plain notes); then the Sign-in settings sheet starts below.

FORM: Checkpoint, extended. seed: none (pinned) "Admin UI with impeccable: identity settings and a masked list of linked identities" (PLAN Phase 7)

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
