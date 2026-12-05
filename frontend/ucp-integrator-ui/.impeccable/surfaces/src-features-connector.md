---
version: 1
slug: "src-features-connector"
primary_target: "src/features/connector"
related_targets: ["src/app/router.tsx"]
---

# Connector workspace (Phase 2)

Mode: Operate. Build path: code-led. Inherits the Checkpoint world (DESIGN.md); no system change.

Audience/job: integration engineers set up the one store connector from a template, store its credential, map each canonical operation (request template, JSONPath response mapping, error rules), test against the live platform, then publish and roll back versions. Ops staff read what the live connector can do (capability matrix) and its version history. Viewers read only; write actions hidden or disabled.

Constraints: en + ka; WCAG 2.2 AA; 44px targets; no horizontal page scroll (code blocks scroll inside themselves); phones read status and history, editing is desktop-first but must not break on mobile.

## Direction contract

THESIS: The connector is a customs declaration being filed: each operation is a numbered line on a ruled form, cleared only by a live test, and the version is stamped when published. Refuses the IDE-in-a-browser look (dark editor panes, tabs of code).

OWN-WORLD: Same paper ground, white ruled sheets, navy ink, square corners, dashed perforations. Code (paths, templates, JSON) in Noto Sans Mono on paper-tinted wells with hairline rules, never dark. State inks only for test verdicts and version stamps; JSONPath chips in navy outline.

STORY: The engineer always knows which version they are editing, what is unsaved, what passed, and what blocks publishing. Click a value in the sample response and its JSONPath lands in the focused mapping field.

FIRST VIEWPORT: Header sheet: connector name, version picker, stamp of the version state, the draft→tested→published stage strip, primary actions (Test all, Publish). Tabs: Overview · Operations · Credentials. Operations: left ruled list of 20 operations grouped by port with per-op last result; right the operation sheet with Request / Response mapping / Errors sections and the test result below.

FORM: Checkpoint, extended; structure chosen by the user (workspace tabs) over guided-setup and definition-first. seed: none (pinned)

FINISH: built, captured at desktop and mobile, reviewed.
