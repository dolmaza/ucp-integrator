# UCP Integrator — Implementation Plan

> Source: grilling session of 2026-12-04 (decisions Q1–Q34). Key decisions are
> recorded as ADRs in [`docs/adr/`](adr/). This plan obeys
> [`docs/backend/ARCHITECTURE.md`](backend/ARCHITECTURE.md) and
> [`docs/frontend/ARCHITECTURE.md`](frontend/ARCHITECTURE.md); where it is silent,
> the ADRs decide. All UI work goes through the **`impeccable`** skill.

---

## 1. What we are building

A **single-tenant, independently deployable gateway** that sits in front of one
existing e-commerce store and exposes it to AI shopping agents through the
**Universal Commerce Protocol (UCP `2026-08-25`)**, with **AP2 (v0.2) mandates**
for payment authorization. Initial market: **Georgia** (GEL, ka/en/ru, local
PSPs, phone-centric shoppers), then global.

The integrator is a **protocol translator and security gate**. The e-commerce
platform stays the source of truth for **catalog, cart, prices, stock, orders and
payment** (ADR-0003, ADR-0005).

```
 AI agent ──REST/MCP (UCP)──►  ┌───────────────────────── ucp-integrator ─────────────────────────┐
 (signed, RFC 9421)            │ Api: /.well-known/ucp · UCP REST · MCP · OAuth AS · Admin API     │
                               │ Application: negotiation · checkout flow · AP2 verify · policies  │
                               │ Ports (canonical contract) ◄── Connectors:                        │
                               │   • Declarative HTTP connector (JSONPath + Scriban, from UI)      │
                               │   • Code adapters (WooCommerce, …) compiled in                    │
                               │ Worker: order sync (webhooks+polling) · outbox → signed webhooks  │
                               └───────┬─────────────────────────────┬─────────────────────────────┘
                                       │ platform API                │ Postgres · Redis · RabbitMQ
                                       ▼                             ▼
                        E-commerce platform (+ PSP plugins)      Admin UI (React, en/ka)
```

### Scope v1
| Area | In v1 | Deferred |
|---|---|---|
| UCP version | `2026-08-25` only (negotiation layer ready for more) | older/newer versions |
| Transports | REST, MCP | A2A, Embedded |
| Capabilities | `catalog.search`, `catalog.lookup`, `cart`, `checkout`, `fulfillment`, `discount`, `order`, `common.identity_linking`, `common.payment.ap2_mandate`, vendor `com.ucpintegration.shopping.buyer_identity`, `com.ucpintegration.shopping.address_details` | loyalty, split payments, buyer consent |
| Payment paths | (a) hosted-page escalation · (b) wallet token · (c) COD · (d) saved-card HNP — each advertised only if the connector supports it | direct PSP adapters in integrator, refunds via UCP |
| Connectors | WooCommerce (declarative + small C# adapter + PHP companion plugin), Generic custom REST (pure declarative) | CS-Cart, OpenCart, couriers (Trackings.ge, GPost) |
| Admin auth | Local accounts, JWT, roles Admin / Integrator / Viewer | OIDC SSO |
| Hosting | Docker images; documented VPS (compose + Caddy) | DigitalOcean scripts |

---

## 2. Repository layout

```
backend/
  ucp-integrator-api/              .NET 10 solution: Api, Worker, Application, Domain, Infrastructure, BuildingBlocks
  ucp-integrator-mock-shop/        .NET minimal reference shop (tests, demos, conformance runs)
  ucp-integrator-woocommerce-plugin/  PHP companion plugin "UCP Integrator Connector" (ADR-0009)
frontend/
  ucp-integrator-ui/               React 19 admin UI (en + ka)
docs/
  PLAN.md · adr/ · backend/ · frontend/ · research/ · runbooks/
docker-compose.yml                 whole system locally (start-up-skills:local-dev-environment)
```

Everything is introduced **on demand** (ARCHITECTURE §0.1): Redis arrives with the
first cache, RabbitMQ + Worker with order webhooks, etc.

---

## 3. Core design

### 3.1 Canonical contract (ports) — `Application/Abstractions/Commerce/`
The contract every connector implements. Each operation returns `Result<T>`.

| Port | Operations | Required? |
|---|---|---|
| `ICatalogPort` | `Search(query, filters, locale, page)`, `Lookup(ids, locale)` | **required** |
| `ICartPort` | `Create`, `Get`, `SetLines`, `SetBuyer`, `SetShippingAddress`, `SelectFulfillmentOption`, `ApplyDiscountCodes` | **required** (server-side cart, ADR-0003) |
| `IFulfillmentPort` | `GetOptions(cartRef)` | optional → fallback rules (§3.6) |
| `IOrderPort` | `PlacePendingOrder(cartRef)`, `Get(orderRef)`, `ListForCustomer`, `Cancel` | **required** |
| `IPaymentPort` | `GetSupportedPaths()`, `Pay(orderRef, instrument)` → `Paid \| Redirect(url) \| Failed`, `PayWithSavedToken(orderRef, tokenRef)` | **required** (≥1 path) |
| `ICustomerPort` | `FindByPhone`, `GetAddresses`, `ListSavedPaymentTokens` | optional (identity linking, path d) |
| `IOrderEventSource` | `ParseWebhook(request)`, `PollChangedSince(cursor)` | optional (polling fallback) |

A **connector manifest** declares which ports/operations and payment paths a
connector supports. The `/.well-known/ucp` profile, the negotiated capabilities
and the advertised `payment_handlers` are **derived from the manifest** — nothing
is advertised that the connector cannot do.

Canonical models (`CanonicalProduct`, `CanonicalCart`, `Money` in minor units +
ISO currency, `CanonicalAddress` with `district`/`landmark`, `BuyerIdentity` with
`personalId`/`passportNo`) are the only types ports exchange; UCP DTOs never leak
into connectors.

### 3.2 Connectors
- **Declarative HTTP connector** (default): per operation — HTTP method, URL
  template, headers, auth (API key / Basic / OAuth2 client credentials / HMAC),
  request body (**Scriban** template), response mapping (**JSONPath** →
  canonical fields, Scriban for transforms), error mapping (status/body →
  canonical error codes), pagination. Executed in a **sandbox**: Scriban with
  no file/IO/imports, loop & time limits; outbound calls restricted to the
  connector's configured base URLs (SSRF guard).
- **Code adapters**: C# classes in `Infrastructure/Connectors/<Platform>/`
  implementing individual port operations; a connector composes declarative ops
  with code ops. Selected by config; compiled into the image (ADR-0002).
- **Connector configuration** is an aggregate with **versions**:
  `Draft → Tested → Published`, immutable published versions, one-click
  rollback, diff view. "Test" runs each operation against the live platform
  with sample inputs and records the result.

### 3.3 Checkout flow (thin session, platform as source of truth — ADR-0003)
The integrator stores only `CheckoutSession { UcpId, PlatformCartRef,
PlatformOrderRef?, Status, ContinueUrl?, AgentId, LinkedIdentityId?,
timestamps }` — **no prices, lines or stock**.

> The first plan also listed a `LastSignedCheckoutHash` on the session. It was
> never built: at `/complete` the mandate is compared with the cart as the
> platform holds it then (ADR-0013). The session does not yet record that AP2
> was negotiated either; security review finding M2 tracks that
> (`docs/security/threat-model.md`, section 7).

| UCP call | Behaviour |
|---|---|
| `POST /checkout-sessions` | `ICartPort.Create` + set lines → read cart → build UCP checkout → sign `ap2.merchant_authorization` → store hash |
| `GET /checkout-sessions/{id}` | re-read platform cart → rebuild → re-sign if changed |
| `PUT /checkout-sessions/{id}` | apply buyer/address/fulfillment/discount via ports → re-read → re-sign |
| `POST …/complete` | see below |
| `POST …/cancel` | cancel pending order if any, mark `canceled` |

`/complete` pipeline (each step a `Result`; fail fast):
1. Idempotency (`Idempotency-Key`, Redis) and status guard (`complete_in_progress` rejects updates).
2. **AP2 verification**: mandate present (`mandate_required`), SD-JWT signature +
   key binding + `exp`, `vct` match, embedded checkout's `merchant_authorization`
   is ours (by `kid`), open-mandate constraints satisfied.
3. **Re-read platform cart** and compare with the mandate's checkout (id, lines,
   totals, currency). Mismatch → `mandate_scope_mismatch` + freshly signed
   checkout (ADR-0004).
4. Required vendor fields present (`com.ucpintegration.shopping.buyer_identity` / `address_details` per deployment
   config) else `requires_buyer_input`.
5. `IOrderPort.PlacePendingOrder` (stock held by platform; ADR-0005).
6. Payment by **platform** via `IPaymentPort`:
   `Paid → completed` · `Redirect(url) → requires_escalation + continue_url` ·
   `Failed → error (recoverable)`. COD → order on-hold, `completed`.
7. Pending orders auto-cancel after configurable timeout (Worker).
8. Emit domain event → audit + metrics + order webhook pipeline.

### 3.4 Payment paths (ADR-0005)
| Path | UCP handler | Requires connector support |
|---|---|---|
| (a) hosted page | vendor handler `com.ucpintegration.payment.hosted_page` | `Pay` returns `Redirect` |
| (b) wallet token | `com.google.pay` (+ Apple Pay when available) | platform accepts external token |
| (c) cash on delivery | `com.ucpintegration.payment.cash_on_delivery` | platform COD method |
| (d) saved card, human-not-present | AP2 open mandate + `com.ucpintegration.payment.saved_token` | `ListSavedPaymentTokens` + `PayWithSavedToken` |

Path (d) guardrails (ADR-0006): off by default; Admin enables + accepts
liability terms; requires linked identity; token is a **platform** payment
token — integrator stores only `LinkedIdentity ↔ platformTokenId`; enforced
merchant limits (per-order max, per-day per-shopper max, allowed categories) on
top of mandate constraints; SMS notification after every charge; card saving
only happens in a human-present hosted-page payment with explicit consent.

### 3.5 Security model (ADR-0007)
- **Agent authentication**: RFC 9421 signatures verified against keys from the
  agent's UCP profile (`UCP-Agent` header; profile fetch cached, SSRF-guarded);
  optional API keys for private partners; principal must match profile.
- **Agent registry**: auto-discovered agents land as `PendingApproval` / `Allowed`
  / `Denied` per deployment policy; per-agent rate limits (Redis token bucket).
- **Key vault** `IKeyVault`: local AES-GCM encrypted store (master key from
  env/secret file) by default; adapters for Azure Key Vault / AWS KMS / HashiCorp
  Vault later. Holds ES256 signing keys (profile `keys`, `merchant_authorization`,
  webhook signatures) and platform credentials. Rotation from UI; retired keys stay
  published until expiry.
- **Admin**: ASP.NET Core Identity local accounts, JWT + rotating refresh, roles
  Admin / Integrator / Viewer, first-run seeded Admin with forced password change.
- **PII**: field-level encryption (phone, address, personal ID), masked in UI and
  logs, audit payloads stored masked; Admin "reveal" is itself audited;
  configurable retention (default 90 days) with Worker purge job.
- **Hardening**: OWASP baseline (`start-up-skills:api-security`), HTTPS only,
  strict CORS for admin, request size limits, Scriban sandbox, outbound
  allow-list, dependency/image scanning in CI.

### 3.6 Fulfillment
Platform `IFulfillmentPort` first; otherwise **fallback rules** configured in the
UI: flat rate per city/region, free-over-threshold, pickup. Fees are itemized
(Georgian e-commerce law).

### 3.7 Identity linking (ADR-0008)
Integrator hosts an **OAuth 2.0 authorization server** (Authorization Code + PKCE
S256, RFC 8414/9728 metadata, scopes `dev.ucp.shopping.*`). Shopper login is an
**SMS OTP** to their phone (`ISmsSender`; first adapter **Brevo** transactional SMS), then
`ICustomerPort.FindByPhone` links the platform customer. Off by default per
deployment; guest checkout always works.

### 3.8 Orders & webhooks
Platform webhooks (via mappings or the Woo plugin) **and** polling fallback feed
`OrderStatusChanged`; an **outbox** + RabbitMQ deliver **signed** UCP order
webhooks to the agent platform with retries/backoff and a dead-letter view in UI.

### 3.9 Observability & monitoring (ADR-0010)
OpenTelemetry traces/metrics + Serilog → OTLP. Metrics: requests/latency/errors by
capability, transport, agent; upstream platform latency/errors per operation;
checkout funnel (created → ready → completed / escalated / failed); mandate
rejections by reason. In-app dashboard reads aggregates via the Admin API
(Prometheus query); Grafana stack optional in compose. Searchable **audit log**
in Postgres (agent, capability, outcome, latency, masked payload).

---

## 4. Admin UI (`frontend/ucp-integrator-ui`, en + ka)

Built **exclusively with the `impeccable` skill** (design context → shape →
build → critique/audit → polish), on top of `start-up-skills:frontend-scaffolder`
conventions (feature slices, TanStack Query/Router, Zustand, Zod, RHF, Tailwind).
i18n from day one (no hard-coded strings; ka typography checked — Georgian
script needs a font with full Mkhedruli coverage).

| Feature slice | Screens |
|---|---|
| `auth` | login, forced password change, session handling |
| `overview` | health of platform connection, published connector version, live load, alerts |
| `connector` | capability matrix (from manifest), operation list, **mapping editor** (request template, JSONPath field mapper with click-to-map from a sample response, error mapping), test runner with live result diff, versions (draft/tested/published, diff, publish, rollback) |
| `payments` | payment path toggles (only those the connector supports), saved-card policy + limits + liability acknowledgement |
| `fulfillment` | fallback shipping rules |
| `agents` | registry (approve/deny), per-agent rate limits, API keys |
| `security` | signing keys (rotate, retire), vault-held credentials (write-only), webhook signing |
| `identity` | identity linking on/off, SMS (Brevo) config — API key, sender name, test send, OTP policy |
| `monitoring` | load/latency/error charts, checkout funnel, upstream health, webhook delivery queue & dead letters |
| `audit` | searchable request log, masked payloads, audited "reveal" |
| `settings` | store profile, locales, buyer-identity field requirements, data retention, users & roles |

---

## 5. Phased delivery

Each phase ends with green tests, updated docs, and a demo against the mock
shop. Skills named per step are the ones to invoke.

### Phase 0 — Foundations
1. `start-up-skills:solution-scaffolder` → `backend/ucp-integrator-api` (Api,
   Application, Domain, Infrastructure, BuildingBlocks, test projects,
   ArchitectureTests).
2. `start-up-skills:frontend-scaffolder` → `frontend/ucp-integrator-ui`.
3. `start-up-skills:local-dev-environment` → `docker-compose.yml` (api, ui,
   Postgres) + Swagger with JWT.
4. `start-up-skills:observability-stack` baseline (Serilog, OTel).
5. `start-up-skills:containerization-cicd` → Dockerfiles, health probes, CI.
6. `impeccable` → establish design context (product, users = merchant ops /
   integration engineers, tone, en/ka) and the design system / `DESIGN.md`.
7. `start-up-skills:git-workflow` conventions; ADRs in `docs/adr/`.

### Phase 1 — Admin access & shell
1. `start-up-skills:api-security`: Identity, local accounts, JWT + rotating
   refresh, roles, seeded Admin.
2. UI (`impeccable`): app shell, navigation, login, i18n switch, empty overview.

### Phase 2 — Canonical contract & declarative connector engine
1. `ddd-modeling`: `ConnectorConfiguration` aggregate with versions; canonical
   models; port interfaces + manifest.
2. Declarative engine: HTTP executor, auth schemes, Scriban sandbox, JSONPath
   mapper, error mapping, SSRF allow-list. `IKeyVault` (local) for platform
   credentials.
3. `backend/ucp-integrator-mock-shop`: catalog, server-side cart, orders,
   payment simulator (paid / redirect / fail / saved token), COD, webhooks.
4. "Generic REST" connector config for the mock shop (proves requirement 7).
5. `cqrs-result-pattern` + `minimal-api-endpoints`: admin API for connectors,
   test runs, publish/rollback.
6. UI (`impeccable`): connector capability matrix, mapping editor, test runner,
   versions/diff/rollback.
7. `dotnet-testing`: engine unit tests, WireMock integration tests per operation.

### Phase 3 — UCP core over REST
1. Generate C# models from official UCP JSON Schemas (build-time codegen,
   pinned to `2026-08-25`); document in `docs/research/ucp.md`.
   *Delivered as hand-written models checked against the vendored schemas
   instead of codegen; see ADR-0011.*
2. `/.well-known/ucp` profile builder (derived from manifest + keys), caching
   headers.
3. Version & capability negotiation (intersection, extension pruning, error codes).
4. Catalog search/lookup (Redis cache-aside, short TTL — `hybrid-persistence`).
5. Cart + checkout sessions (thin session record, EF Core), fulfillment with
   fallback rules, discount, vendor extensions `com.ucpintegration.shopping.buyer_identity` + `address_details` (schemas published under `https://ucpintegration.com/ucp/`).
6. `Idempotency-Key`, `Request-Id`, UCP error envelope/messages.
7. CI job running the **official UCP conformance suite** against api + mock shop.
8. UI (`impeccable`): fulfillment rules, buyer-field requirements, store settings.

### Phase 4 — Agent security
1. RFC 9421 verification + `UCP-Agent` profile fetch/caching; Web Bot Auth support.
2. Agent registry aggregate, approval policy, API keys, per-agent rate limiting.
3. Signing-key lifecycle in `IKeyVault` (generate, publish, rotate, retire).
4. PII field encryption, masking, retention purge.
5. UI (`impeccable`): agents, keys & credentials, retention settings.
6. `security-review` pass on the phase.

### Phase 5 — AP2 & payments
1. `merchant_authorization`: JCS (RFC 8785) canonicalization + detached ES256 JWS.
2. AP2 verifier library (SD-JWT + KB, `vct`, `exp`, constraints); test vectors
   from AP2 Python samples.
3. `/complete` pipeline (§3.3), cart re-validation, pending order, payment
   result mapping, escalation `continue_url`, payment callback/return handling.
4. Payment paths (a)–(d) + manifest-driven `payment_handlers` advertisement.
5. Saved-card guardrails (limits, opt-in, liability acknowledgement).
6. UI (`impeccable`): payments page, saved-card policy.
7. E2E tests for every path against the mock shop, incl. price-drift rejection.

### Phase 6 — Orders, Worker & webhooks
1. Add `Worker` project + RabbitMQ + outbox (introduced together, §0.1).
2. Platform webhook ingest (mapped) + polling fallback → `OrderStatusChanged`.
3. Signed UCP order webhooks with retry/backoff/dead-letter; `order` capability
   endpoints.
4. Pending-order timeout cancellation; PII retention purge job moves here.
5. UI (`impeccable`): webhook delivery queue, dead letters, replay.

### Phase 7 — Identity linking
1. OAuth AS (Auth Code + PKCE, metadata, scopes, token issuance/revocation).
2. `ISmsSender` + **Brevo** transactional SMS adapter (API key in `IKeyVault`; verify Georgian (+995) delivery and sender-ID registration first); OTP throttling & lockout.
3. `ICustomerPort` usage: link by phone; saved addresses; saved payment tokens
   (path d).
4. Hosted login/consent pages (en/ka) — `impeccable`.
5. UI (`impeccable`): identity settings, linked identities list (masked).

### Phase 8 — MCP transport
1. MCP server endpoint exposing the same Application handlers as tools
   (`structuredContent`, `meta["ucp-agent"]`), declared in the profile.
2. Shared auth/rate-limit/audit pipeline; transport-level E2E tests.
   *Delivered as a stateless Streamable HTTP endpoint at `/ucp/mcp` over a transport-neutral
   `UcpPipeline`; see ADR-0016.*

### Phase 9 — WooCommerce connector
1. `start-up-skills:provider-research` → `docs/research/woocommerce.md`
   (REST v3, Store API `Cart-Token`, gateway behaviour of BOG/TBC/Flitt plugins).
2. PHP companion plugin `backend/ucp-integrator-woocommerce-plugin`:
   customer-by-phone, external-token pay, saved-token list/pay, payment-method
   capabilities, signed order webhooks, HMAC auth with the integrator. Own CI
   (PHPUnit + WP test env, plugin zip artifact).
3. Woo connector = declarative mappings + small C# adapter (order placement,
   payment result interpretation).
4. Integration tests against a dockerized WordPress + WooCommerce + plugin.
5. Conformance suite run against the Woo setup.
   *Delivered without a C# adapter: catalog and cart use the Store API, and the plugin covers orders, payment,
   customers and order changes, so every operation is declarative; see ADR-0017. The research is in
   `docs/research/woocommerce/REPORT.md`.*

### Phase 10 — Monitoring & audit
1. Business metrics (`observability-stack`), Admin API aggregates, optional
   Grafana stack + dashboards as code (`grafana-dashboards`).
2. Audit log write path (masked) + Dapper read service with search/filter.
3. UI (`impeccable` + `dataviz`): monitoring dashboard, checkout funnel, upstream
   health, audit search & audited reveal, overview alerts.
   *Delivered with the in-app dashboard reading Postgres (the audit log, checkout timestamps and
   upstream rollups), so it works without the optional Grafana stack; OpenTelemetry metrics feed the
   provisioned Grafana dashboard and alert rules alongside. Both transports are audited in `UcpPipeline`,
   and a reveal is recorded before the payload is opened; see ADR-0018.*

### Phase 11 — Hardening & release
1. `performance-optimization` baseline + load test (k6) on catalog & checkout.
2. Full `security-review`; threat model doc (`docs/security/threat-model.md`).
3. `impeccable` audit + polish across all screens (a11y, ka typography, empty/
   error states).
4. VPS deployment: compose + Caddy (TLS), backups, runbook
   (`docs/runbooks/deploy-vps.md`); `release-pipeline` (semver, images, SBOM).
5. Merchant onboarding guide (connect store → map → test → publish → approve agents).
   *Delivered as a k6 baseline under `perf/` (`docs/performance/baseline.md`; one bounded Npgsql pool per
   process fixed refused connections under bursts), the threat model with its findings fixed (trusted-proxy
   forwarded headers, a required public origin, body limits), an audit of every screen in en and ka at desktop
   and phone widths with axe and the design detector, the `deploy/vps/` bundle (Caddy with an agent host and a
   same-origin admin host, file secrets, backups) with its runbook, a manual semver release to GHCR with Trivy
   and SBOMs, gated deploy and rollback workflows (`docs/cicd/PIPELINE.md`), and the merchant onboarding guide
   (`docs/runbooks/merchant-onboarding.md`); see ADR-0019.*

---

## 6. Testing strategy
- **Unit**: domain (session status machine, connector versioning, policies),
  AP2 verifier, JCS/JWS, mapping engine, negotiation.
- **Integration**: Postgres/Redis/RabbitMQ via Testcontainers; connectors via
  WireMock; Woo via dockerized WordPress.
- **E2E**: WebApplicationFactory + mock shop: every capability and payment path;
  official **UCP conformance suite** in CI.
- **Architecture tests**: NetArchTest guards; UCP DTOs never referenced from
  connectors.
- **Frontend**: Vitest/RTL/MSW for features; Playwright for mapping-publish,
  agent approval, payment settings journeys.

## 7. Risks & mitigations
| Risk | Mitigation |
|---|---|
| UCP/AP2 are young (AP2 v0.2, algorithm inconsistencies) | Pin versions; isolate protocol code behind negotiation + codegen; track spec releases |
| No .NET SDK | Schema codegen + conformance suite in CI |
| Georgian PSP plugins can't accept external tokens / saved-card charges | Paths advertised only when supported; hosted-page escalation + COD always available |
| Platform cart APIs vary | Server-side cart is a required port; code adapter escape hatch; Woo plugin |
| Mapping mistakes break checkout | Draft→test→publish, rollback, live test runner, upstream error metrics |
| Saved-card abuse / liability | Off by default, mandate constraints + merchant limits, SMS notice, audit |
| PII exposure | Field encryption, masking, retention purge, audited reveal |

## 8. Open items (non-blocking)
- Vendor namespace: **`com.ucpintegration.*`** (domain `ucpintegration.com`, working choice 2026-12-04; to be finalized before first public release — renaming breaks agents that negotiated it). Kept in one constant + config so a rename is a one-line change.
- ~~SMS gateway~~ → **Brevo** (decided 2026-12-04, ADR-0008).
- Which Georgian Woo payment plugins support external tokens / saved tokens — user will provide; until then (b)/(d) stay connector-gated and
  are verified in Phase 9 research. Not blocking: (a) + (c) work regardless.
