# UCP Integrator

> 🇬🇪 [ქართული ვერსია (ძირითადი)](README.md) · 🇬🇧 English

A single-tenant UCP gateway that exposes any existing e-commerce store to AI shopping agents through the **Universal Commerce Protocol** (`UCP 2026-08-25`) with **AP2** (`v0.2`) payment mandates — built for the **GAIA National AI Hackathon 2026 (December 2026)**.

The store's platform stays the single source of truth for catalog, cart, prices, stock, orders, and payment; UCP Integrator sits in front of it as a protocol translator and security gate.

![The problem: every store speaks its own dialect](docs/images/readme-problem.png)

![The solution: one gateway for every platform](docs/images/readme-solution.png)

![How it works: one order, end to end](docs/images/readme-flow.png)

Demo video (2 min, Georgian): [`docs/demo-video/`](docs/demo-video/README.md)

## System design and architecture

The store platform, UCP Integrator's control and security gate, and the AI shopping agent are strictly separated. Every decision touching authorization, pricing, mandates, and payment runs in deterministic code outside the LLM.

```mermaid
flowchart LR
    AGENT["AI Shopping Agent<br/>e.g. Claude MCP Connector<br/>(backend/ucp-connector/)"]
    ADMIN["Merchant Admin<br/>Browser"]

    subgraph Integrator["UCP Integrator (.NET 10 + React 19)"]
        UAPI["UCP API<br/>/.well-known/ucp · /ucp/v1<br/>/ucp/mcp · /oauth"]
        SEC["Security Gate<br/>RFC 9421 · Agent Approval<br/>AP2 Mandates · Rate Limit"]
        ENG["Connector Engine<br/>Declarative REST (JSONPath + Scriban)<br/>WooCommerce Adapter"]
        WRK["Worker + RabbitMQ<br/>Outbox · Order Webhooks · Polling"]
        DB[("Postgres + Redis<br/>AES-GCM Vault · Masked Audit Log")]
        AUI["Admin UI<br/>(React 19 · ka / en)"]
    end

    STORE["Store Platform + PSP<br/>WooCommerce / REST / Mock Shop"]

    AGENT <-->|"UCP 2026-08-25 (REST / MCP)<br/>Two-way RFC 9421 signatures"| UAPI
    UAPI --> SEC --> ENG
    ENG <-->|"Store API (SSRF-guarded)"| STORE
    STORE -->|"HMAC Order Webhooks"| UAPI
    UAPI --> DB
    UAPI --> WRK
    WRK --> DB
    WRK -->|"Signed Order Webhooks"| AGENT
    ADMIN --> AUI --> UAPI
```

### End-to-end flow with the Claude MCP Connector

To demonstrate the integrator with a real AI agent, this repository includes the **Claude MCP Connector** ([`backend/ucp-connector/`](backend/ucp-connector/README.en.md)): a Georgian shopper adds it once to `claude.ai` as a custom connector and stores their delivery address and sandbox card in an encrypted vault. In chat, Claude calls UCP Integrator using RFC 9421-signed UCP requests, searches the store's catalog, clarifies only what matters, and renders an in-chat MCP App offer card with 1–3 options. The shopper presses **Accept** themselves (using an app-only one-time token invisible to the model), which calls UCP Integrator's `/checkout-sessions/{id}/complete` with the card token — the integrator re-validates the cart and price, the store creates the order and charges via its own PSP, and Claude never sees any card or personal data.

See [`backend/ucp-connector/README.en.md`](backend/ucp-connector/README.en.md) for the connector's detailed architecture and local setup.

## How the AI solves the task

The AI (Claude or any UCP/MCP agent) handles only what requires judgement:
- understanding free-form requests (in Georgian or English) and deciding which clarifying questions matter based on the live store catalog;
- dynamically searching, comparing products, explaining its choices, and handling error scenarios (declined cards, out-of-stock items, price changes) without scripted flows.

Everything touching security, authorization, pricing, mandates, and payment — agent approval, RFC 9421 signatures, AP2 mandate verification, cart re-validation on `/complete`, rate limiting, and the encrypted vault — runs entirely in **deterministic code**.

**Why UCP + AP2 for Georgia:** global agentic commerce stacks are tied to Stripe/Visa/Mastercard rails, whereas Georgian online stores rely on local bank terminals and diverse platforms (WooCommerce, custom REST). **UCP** decouples the commerce protocol from the payment rail: UCP Integrator onboards a store onto one standard contract while payment settles through the store's own PSP.

## Live demo, accounts and adding a connector

### Live environments and demo accounts

| Service | URL | Demo account |
| --- | --- | --- |
| **UCP Integrator — Admin UI** | https://admin.207-154-208-228.sslip.io/ | `giorgi.dolmazashvili@gmail.com` / `AIHack!@1234` |
| **AI Connector (Claude MCP)** | https://ucp-gateway-ge.swedencentral.cloudapp.azure.com/ | Register directly on the platform (sandbox cards below) |

### 1. Add the Claude MCP Connector (`claude.ai`)

1. Open the **AI Connector**: https://ucp-gateway-ge.swedencentral.cloudapp.azure.com/
2. Register an account and add:
   - a delivery address (e.g., label `სახლი`);
   - sandbox test cards:
     - **Approve (`ძირითადი`):** `4111 1111 1111 1111` (any future expiry and CVC)
     - **Decline (`უარყოფილი`):** `4000 0000 0000 0002`
3. On the Dashboard, generate your personal connector URL (`https://ucp-gateway-ge.swedencentral.cloudapp.azure.com/mcp/<token>`).
4. In `claude.ai`, go to **Settings → Connectors → Add custom connector**, paste the URL, and save.
5. Enable the connector in a new chat and keep **UCP Integrator Admin UI** (`https://admin.207-154-208-228.sslip.io/`) open in another window to watch signed agent requests, orders, and audit logs live.

### 2. Add a store connector in UCP Integrator

1. Sign in to UCP Integrator Admin UI (`https://admin.207-154-208-228.sslip.io/` or locally at `http://localhost:5173` with `admin@local.dev` / `Dev!Passw0rd`).
2. Open **Connector**, choose a template (**Mock shop (Generic REST)** or **WooCommerce**), and create a draft.
3. Under **Connection → Credentials**, store the store's API key (for Mock shop: `mock-shop-api-key` = `mock-shop-dev-key`).
4. Click **Test all operations** (verifies catalog, cart, and order create/cancel), then **Publish**.
5. Under **Payments**, enable the desired handlers (`wallet`, `hosted_page`, `cash_on_delivery`), and under **Agents**, approve incoming AI agent profiles.

See [`docs/connectors/MAPPING.md`](docs/connectors/MAPPING.md) for mapping your own store platform.

### 3. Example scenarios (in Claude chat)

Seeded mock-shop catalog: `საფერავი 2021` (34.50 GEL), `ქინძმარაული` (29.90 GEL), `ჩურჩხელა ნიგვზით` (6.50 GEL), `სვანური მარილი 250 გ` (8.00 GEL), `ხმელი სუნელი 100 გ` (4.75 GEL), `სულგუნი 1 კგ` (22.00 GEL, out of stock).

| # | Prompt or action | Expected result in chat | What UCP Integrator Admin shows |
| --- | --- | --- | --- |
| 1 | `მაჩვენე საფერავი` | Shows `საფერავი 2021` with price and availability | Signed `catalog.search` request |
| 2 | `ღვინო მიყიდე` | Claude does not buy on a vague prompt — asks which wine (`საფერავი 2021` or `ქინძმარაული`), quantity, and budget | — |
| 3 | Answer the questions and ask for options | In-chat offer card (1–3 options) with delivery, total, and reasoning | Prepared UCP checkout sessions |
| 4 | Press **Accept** on one option | Card shows paid ✓ with order number | `/complete`, paid order; remaining checkouts cancelled |
| 5 | `ჩურჩხელა მიყიდე, ბარათით „უარყოფილი“` → **Accept** | Declined with store reason; offer stays open | `/complete` returns `payment_failed`; order stays unpaid |
| 6 | `რა სტატუსშია ჩემი შეკვეთა?` | Returns order number, line items, and shipment status | Signed `GET /orders/{id}` |

See [`backend/ucp-connector/docs/demo/scenarios.md`](backend/ucp-connector/docs/demo/scenarios.md) for the full scenario sheet.

## Local setup and run

Prerequisite: Docker only.

```bash
docker compose up -d --build                                    # API + Worker + Admin UI + Mock Shop
docker compose --profile observability up -d --build            # + OTel Collector, Tempo, Loki, Prometheus, Grafana
```

- **Admin UI:** `http://localhost:5173` (`admin@local.dev` / `Dev!Passw0rd`)
- **UCP API & Swagger:** `http://localhost:8080/.well-known/ucp` · `http://localhost:8080/swagger`
- **Mock Shop:** `http://localhost:5080`

See [`docs/developer-guide.md`](docs/developer-guide.md) for all ports, containerless development, and production settings, and [`backend/ucp-connector/README.en.md`](backend/ucp-connector/README.en.md) for running the Claude MCP Connector locally.

## Real vs. mock

| Component | Status |
| --- | --- |
| UCP Integrator API & Worker (`.NET 10`), `/.well-known/ucp`, UCP REST & MCP transport, `/complete`, orders, OAuth Identity Linking, Outbox/Webhooks | **Real** (passes the official UCP conformance suite in CI) |
| Declarative HTTP Connector (JSONPath + Scriban), WooCommerce adapter & PHP companion plugin, React 19 Admin UI (`ka`/`en`) | **Real** |
| Security: two-way RFC 9421 signing, Agent Approval, AP2 mandate verification, AES-GCM Vault, PII encryption, masked Audit Log | **Real** |
| Claude MCP Connector (`backend/ucp-connector/`): Streamable HTTP MCP, MCP App card, Vault, RFC 9421 | **Real** |
| Demo store & payments | **Test/Sandbox.** Reference mock shop (`backend/ucp-integrator-mock-shop`, REST API + payments + webhooks) and sandbox card tokens (WooCommerce dev stack is also tested in CI). No real money or card data anywhere |
| AI model | Shopper's own Claude on `claude.ai` via Custom Connector |

## Technologies, AI models and protocols

| Component | Version | Purpose |
| --- | --- | --- |
| UCP & AP2 | `2026-08-25` / `v0.2` | Commerce protocol (catalog, cart, checkout, `/complete`, fulfillment, discount, orders) & payment mandates |
| MCP & MCP Apps (`io.modelcontextprotocol/ui`) | `2026-01-26` | Agent transport and in-chat offer card |
| RFC 9421 / RFC 9530 / RFC 7638 | — | Two-way HTTP signatures (ES256 / Ed25519), `Content-Digest`, JWK thumbprints |
| .NET, ASP.NET Core, EF Core, Dapper, BouncyCastle, Scriban, JsonPath.Net | `10.0` | UCP Integrator API, Worker & Mock Shop (Clean Architecture) |
| PostgreSQL, Redis, RabbitMQ | — | Database, cache, Outbox & Order Webhooks |
| React, TypeScript, Vite, Tailwind, TanStack | `React 19` | Admin UI (`ka` / `en`) |
| PHP / WooCommerce Plugin | `PHP 8.1+` | Companion plugin for WooCommerce stores |
| Python, FastAPI, MCP SDK, `cryptography`, SQLite (`backend/ucp-connector/`) | `3.13` / `2.3` | Claude MCP shopping connector |
| Docker Compose, Caddy, OpenTelemetry, Grafana, Prometheus, Tempo, Loki, k6 | Caddy `2.10` | Deployment, automatic HTTPS, observability & load testing |
| Claude (Anthropic) | `claude.ai` | Shopping AI agent (Tool Calling, Custom Connector) |

## Error scenarios

| Situation | What happens |
| --- | --- |
| Unapproved or unknown agent | Enrolls as `PendingApproval` and is refused with `403` until approved by an admin |
| Forged, expired, or missing RFC 9421 signature | Request/response rejected; incident logged to Audit Log |
| Agent rate limit exceeded (`429`) | Per-agent throttling with `Retry-After`; clients retry automatically |
| Price, stock, or cart drift before `/complete` | AP2/checkout re-validation stops payment and returns updated totals |
| Card declined by store/PSP | `/complete` returns `payment_failed` / `declined`; order stays unpaid |
| Payment escalation (Hosted Page / 3-D Secure) | `requires_escalation` / `requires_action` with the store's `continue_url` |
| Duplicate `/complete` or lost network response | Idempotency key prevents double orders and returns the existing order |
| Store or agent webhook delivery failure | Worker delivers from Outbox via RabbitMQ (retries + polling fallback); inbound store webhooks are HMAC-verified |
| Malicious URL / SSRF attempt in connector or agent profile | Outbound HTTP calls are SSRF-guarded and block internal networks |

## Trade-offs

- **Store stays source of truth (ADR-0003):** the integrator does not mirror catalogs or inventory — avoiding price drift at the cost of depending on store API latency (mitigated with Redis caching).
- **Single-tenant architecture:** one instance per store simplifies isolation and security (separate vault and signing keys), while onboarding many stores requires per-store deployment or orchestration.
- **Declarative HTTP connector + compiled adapters (ADR-0001/0002):** standard REST stores connect from the UI with zero code (JSONPath + Scriban), while complex platforms (WooCommerce) use a compiled adapter and companion plugin.
- **Payment runs on the store's platform (ADR-0005):** the integrator never stores card numbers or replaces the merchant's PSP, reducing PCI-DSS scope and fitting Georgian local banks.
- **Sandbox cards and mock shop in demo:** real cards and production credentials are excluded per hackathon rules.

## Scaling

- **Performance targets & k6 baseline ([`docs/performance/baseline.md`](docs/performance/baseline.md)):** on a 2–4 vCPU VPS, one instance targets `catalog` p95 < 300 ms (50 req/s) and `checkout` p95 < 600 ms (10 checkouts/s).
- **Multi-merchant rollout:** each store runs as an isolated Docker/VPS/K8s deployment using `deploy/vps/`, shared GHCR images (`release.yml`), and Prometheus/Grafana/Tempo/Loki observability.
- **Async workload isolation:** order sync and webhooks run in a separate Worker (RabbitMQ + Outbox) so slow webhook targets never block the API.
- **New platforms and payment rails:** canonical ports (`ICatalogPort`, `ICartPort`, `IOrderPort`) allow adding CS-Cart, OpenCart, local couriers, and real TBC/BOG PSP adapters without touching the core.

## Further documentation

- **UCP Integrator:** [Developer guide (ports, accounts, containerless dev)](docs/developer-guide.md) · [Plan](docs/PLAN.md) · [ADRs](docs/adr/) · [Connector mapping](docs/connectors/MAPPING.md) · [Merchant onboarding](docs/runbooks/merchant-onboarding.md) · [VPS runbook](docs/runbooks/deploy-vps.md) · [Threat model](docs/security/threat-model.md) · [Performance baseline](docs/performance/baseline.md) · [Georgia e-commerce research](docs/research/georgia-ecommerce-market/REPORT.md)
- **Claude MCP Connector:** [`backend/ucp-connector/README.en.md`](backend/ucp-connector/README.en.md) · [Security](backend/ucp-connector/docs/security.md) · [Deployment](backend/ucp-connector/docs/deployment.md) · [Demo scenarios](backend/ucp-connector/docs/demo/scenarios.md)
- **Demo & languages:** [Demo video (2 min)](docs/demo-video/README.md) · [ქართული README](README.md)
