# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Two primary personas with equal weight, each owning their own areas of the admin UI:

- **Integration engineer** (an in-house developer or an agency): connects the store's platform to the integrator. Maps connector operations (HTTP + JSONPath + Scriban templates), runs live tests against the platform, publishes and rolls back connector versions, and manages signing keys, vault credentials and webhook signing. They are comfortable with HTTP traces, JSON payloads and error codes, and expect to see them.
- **Merchant operations staff** (store owner or ops team): keeps agent commerce running day to day. Checks the platform connection and live load, approves or denies AI agents, sets payment paths and saved-card limits, watches the checkout funnel, upstream health and webhook dead letters, and searches the audit log. They need plain-language status first and detail on demand.

Ops staff often check status, approve agents and read alerts from a phone, so mobile is a real usage scene, not a fallback.

## Product Purpose

UCP Integrator is a single-tenant gateway that sits in front of one existing e-commerce store and exposes it to AI shopping agents through the Universal Commerce Protocol (UCP `2026-08-25`), with AP2 mandates for payment authorization. It is a protocol translator and a security gate: the store's platform stays the source of truth for catalog, cart, prices, stock, orders and payment.

The admin UI is where a merchant makes their store agent-ready and keeps it safe: connect and map the platform, decide what agents may do and how they may pay, and see what agents are actually doing.

Success: a Georgian merchant goes from "connect store" to "map → test → publish → approve agents" without writing code, and afterwards trusts what the dashboard tells them about agent traffic, money and risk.

## Positioning

- Nothing is advertised to agents that the connected platform cannot actually do: the UCP profile, negotiated capabilities and payment handlers are derived from the connector manifest.
- A declarative connector (mapped and tested in the UI, versioned draft → tested → published with rollback) works with custom platforms without code; compiled adapters (WooCommerce first) cover the common platforms.
- Built for the Georgian market first: GEL, Georgian / English / Russian shopper locales, local PSPs, phone-centric shoppers (SMS OTP identity linking, personal ID and landmark-style address fields), Georgian e-commerce law (itemized fees).

## Operating Context

- One deployment per store (Docker images; reference target is a VPS with docker compose and Caddy). The admin UI is the operator console for that one deployment.
- Admin roles: **Admin**, **Integrator**, **Viewer**. Local accounts with a forced password change on first run.
- Feature areas (from `docs/PLAN.md` §4): auth, overview, connector (capability matrix, mapping editor, test runner, versions/diff/rollback), payments, fulfillment, agents, security, identity, monitoring, audit, settings.
- Risky actions exist and need deliberate UX: publishing a connector version, enabling saved-card charges (with a liability acknowledgement), revealing masked PII (itself audited), rotating or retiring keys.
- PII (phone, address, personal ID) is masked by default everywhere in the UI.

## Capabilities and Constraints

- Admin UI languages: **English and Georgian (ka)** from day one; no hard-coded strings. Georgian uses the Mkhedruli script, so every typeface must have full Mkhedruli coverage and layouts must tolerate longer Georgian strings.
- Stack is fixed by `docs/frontend/ARCHITECTURE.md`: React 19, Vite, TypeScript strict, TanStack Query/Router, Zustand, Zod, React Hook Form, Tailwind CSS v4, feature slices.
- Money is shown in minor units converted to currency (GEL first); amounts and fees are itemized.
- Undecided: final vendor namespace and domain (`com.ucpintegration.*` / `ucpintegration.com` is the working choice until the first public release, PLAN.md §8). Which Georgian payment plugins support wallet or saved tokens (affects which payment paths appear).

## Brand Commitments

- Own product, own brand: shipped to many stores as **UCP Integrator**, and each merchant sees our brand inside their deployment (not white-label).
- No logo, palette or typeface is committed yet; the visual world is established by Impeccable new-work.

## Evidence on Hand

- Product decisions: `docs/PLAN.md`, `docs/adr/0001`–`0010`.
- No real merchant data, customers, testimonials, screenshots or metrics exist yet. Future work must not fabricate them; demos use the mock shop (`backend/ucp-integrator-mock-shop`, Phase 2).

## Product Principles

1. **Truth over reassurance.** Show what the platform and agents actually did — live test results, real upstream errors, real funnel numbers — never a softened summary that hides a failure.
2. **Two depths, one screen.** Every view leads with a plain-language state for ops and keeps the technical detail (payloads, codes, traces) one step away for engineers.
3. **Safe by default, deliberate to loosen.** Risky capabilities start off; turning them on, publishing or revealing data is an explicit, confirmed and audited act.
4. **Georgian is a first language, not a translation.** Layouts, type and copy are designed for ka and en equally.
5. **Nothing the store can't do.** The UI only offers settings and paths the connector manifest supports; unsupported options are explained, not hidden behind dead toggles.

## Accessibility & Inclusion

- Target **WCAG 2.2 AA** across the admin UI.
- Mobile is a primary context for ops tasks (status, agent approval, alerts): touch targets ≥ 44×44 px, no page-level horizontal scrolling, tables transform rather than overflow.
- Bilingual (en/ka) with full Mkhedruli typography support.
