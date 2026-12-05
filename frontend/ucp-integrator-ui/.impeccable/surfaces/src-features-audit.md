---
version: 1
slug: "src-features-audit"
primary_target: "src/features/audit"
related_targets: ["src/app/router.tsx","src/app/shell/navigation.ts"]
---

# Audit log (Phase 10)

Mode: Operate. Build path: code-led. Inherits the Checkpoint world (DESIGN.md); no system change.

Audience/job: integration engineers trace one agent call (by Request-Id, checkout id or error code) to see what the agent sent and what the gateway answered; ops staff check who called and what was refused. Payloads are masked for every role; an Admin can reveal one entry's full payloads, and the reveal is recorded before it is shown (ADR-0018). Viewers and integrators read masked.

Constraints: en + ka; WCAG 2.2 AA; 44px targets; no horizontal scroll on phones (payloads wrap). Data from GET /admin/audit (keyset paging via nextCursor), GET /admin/audit/{id}, POST /admin/audit/{id}/reveal.

## Direction contract

THESIS: The audit log is the post's register of crossings: one ruled line per call (when, operation, agent, verdict stamp, HTTP status, duration), searched by the identifiers a person actually has in hand. Opening an entry shows the declaration as received and the answer given, with personal data inked out; lifting the ink-out is a deliberate, signed act that the register itself remembers. Refuses the log-viewer wall of monospaced JSON lines and the modal "are you sure".

OWN-WORLD: Paper ground, white ruled sheets, dashed perforation, square corners, navy ink. Outcome stamps: Success cleared, Refused pending, Rejected void, Failed refused. Payloads in mono on paper-tinted panels; masked values keep their dots. The reveal asks in place (ConfirmButton with detail) and, once done, the panels switch to the full text beneath a notice naming that the reveal is recorded.

STORY: The operator types an id or narrows by outcome, operation and transport (filters in the URL, from the dashboard's links too), pages older, opens an entry, reads its facts and masked payloads, and (Admin) reveals it; the entry then lists who revealed it and when.

FIRST VIEWPORT: Heading and lede; Register sheet: search field + outcome filter row with operation and transport selects; ledger lines; Older/Newest paging. Entry (/audit/{id}): back link, operation name with outcome stamp, what the outcome means; Call sheet of facts; Request and Response sheets; Reveal action (Admin) in the header; Reveals sheet.

FORM: Checkpoint, extended. seed: none (pinned) "searchable audit log, masked payloads, audited reveal" (PLAN §4)

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
