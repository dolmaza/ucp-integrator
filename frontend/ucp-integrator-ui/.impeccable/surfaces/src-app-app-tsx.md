---
version: 1
slug: "src-app-app-tsx"
primary_target: "src/app/App.tsx"
related_targets: ["src/features/auth","src/features/overview"]
---

# Admin console shell, sign-in and overview (Phase 1)

Mode: Operate. Build path: code-led (no image generation; Operate surfaces build in code).

Audience/job: merchant ops staff (often on a phone) and integration engineers sign in, land on the overview, see what is real now (gateway reachable, store not connected yet, no connector published) and see the whole product's shape in the navigation, with not-yet-built areas marked by the phase that delivers them. First run forces the bootstrap Admin to set a password before anything else.

Constraints: en + ka from day one (Mkhedruli coverage, longer ka strings); WCAG 2.2 AA; 44px touch targets; no horizontal page scroll. User anti-goals: generic SaaS look, dark terminal costume, toy-like sparseness, desktop-only density.

## Direction contract

THESIS: The console is the border post between AI agents and the store: every state is an official mark on a ruled form. Refuses the category default of rounded cards floating on slate with a blue accent.

OWN-WORLD: Solid navy field (#1D2B4F) owns the rail and the sign-in panel; pale cool paper ground (#F3F4F1) with white form sheets ruled in hairlines; navy ink text. State inks: cleared green #2E6B4F, pending violet #5B3FA0, refused red #B3261E. Noto Sans / Noto Sans Georgian, condensed widths for headings and stamps; Noto Sans Mono only for codes, versions and IDs. Square corners, dashed perforation dividers between form sections, no shadows except overlays.

STORY: The operator understands at a glance what the gateway can and cannot do yet, trusts that nothing is softened, and knows the next step (connect the store). They sign in, switch language, sign out, and on first run set their own password.

FIRST VIEWPORT: Desktop: 248px navy rail left (wordmark, ten areas, future ones muted with their phase), top bar with page title left and language switch + user menu right; work area: page heading, one ruled form sheet with three status fields (Gateway API, Store platform, Published connector) each carrying a stamp, below it the setup sequence as a ruled table. Mobile: navy top bar with menu button opening the rail as a drawer; fields stack. Sign-in: navy panel with wordmark beside a white entry form; on mobile the panel collapses to a band above the form.

FORM: Checkpoint (border-post paperwork and entry stamps), position 1 on the ordered list (chosen as IMPECCABLE'S PICK over the rolled position 4). seed:a397aed721fefa14. Signature move: state is a rubber stamp, condensed caps in a bordered box rotated -4deg, inked in the state colour, settling with a short press animation when a state changes. Raises kept from the round: flat committed colour fields with no gradients; figures right-aligned in tabular numerals; lifecycle states (draft, tested, published) as one fixed-scale stage strip.

FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
