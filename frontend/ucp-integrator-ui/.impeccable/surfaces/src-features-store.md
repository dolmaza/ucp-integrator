---
version: 1
slug: "src-features-store"
primary_target: "src/features/store"
related_targets: ["src/app/router.tsx", "src/app/shell/navigation.ts", "src/features/overview/components/SetupPath.tsx"]
---

# Store settings and fulfillment (Phase 3)

Mode: Operate. Build path: code-led. Inherits the Checkpoint world (DESIGN.md); no system change. Promotes the connector's `Sheet` and form fields to `src/components` so both features share them.

Audience/job: merchant ops staff set what the store tells agents (name, currency, storefront, terms and privacy links) and what a checkout needs from the buyer; they keep the fallback shipping options the gateway quotes when the connector cannot. Integration engineers check whether those options are in play. Admins and integrators edit (the API's ManageIntegration policy); everyone else reads.

Constraints: en + ka; WCAG 2.2 AA; 44px targets; no horizontal page scroll; phones edit too (ops staff), so every rate line stacks to one column with price and threshold side by side.

## Direction contract

THESIS: Settings are the store's standing declaration at the border post: each requirement states its cost to the agent in plain words, and each shipping option is a numbered line on the ruled form.

OWN-WORLD: Paper ground, white ruled sheets, dashed perforation under each sheet heading, square corners, navy ink. State inks only for state: the quoting stamp (In use cleared, Standby void, No options pending) and the Defaults stamp before first save. Option ids in mono; amounts right-aligned in tabular figures.

STORY: The operator sees at once whether the fallback options are what agents are offered, knows what each buyer requirement costs (agents without the extension send the buyer to the storefront), and cannot lose edits silently: a sticky unsaved bar saves, discards, or, when someone else saved first, loads their version.

FIRST VIEWPORT: Settings: heading, Store profile sheet (name + currency, then the three links), then What buyers must give (contact as four bordered radio cards, then a ruled checklist). Fulfillment: heading, Who quotes shipping with its stamp, then Shipping options with the currency in the sheet head and numbered option lines, each with a Delivery/Pickup segmented switch.

FORM: Checkpoint, extended. seed: none (pinned)

FINISH: built, captured at desktop and mobile through the Playwright spec (e2e/store.spec.ts), reviewed in-thread.
