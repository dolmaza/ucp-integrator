# UCP Integrator

> 🇬🇪 [ქართული ვერსია (ძირითადი)](README.md) · 🇬🇧 English

A single-tenant UCP gateway that exposes any existing e-commerce store to AI shopping agents through the **Universal Commerce Protocol** (`UCP 2026-08-25`) with **AP2** (`v0.2`) payment mandates — built for the **GAIA National AI Hackathon 2026 (December 2026)**.

The store's platform stays the single source of truth for catalog, cart, prices, stock, orders, and payment; UCP Integrator sits in front of it as a protocol translator and security gate.

![The problem: every store speaks its own dialect](docs/images/readme-problem.png)

![The solution: one gateway for every platform](docs/images/readme-solution.png)

![How it works: one order, end to end](docs/images/readme-flow.png)

Demo video (Georgian): [`docs/demo-video/ucp-integrator-demo-ka.mp4`](docs/demo-video/ucp-integrator-demo-ka.mp4) · Details: [`docs/demo-video/`](docs/demo-video/README.md)

## System design and architecture

The store platform, UCP Integrator's control and security gate, and the AI shopping agent are strictly separated. Every decision touching authorization, pricing, mandates, and payment runs in deterministic code outside the LLM.

```mermaid
flowchart LR
    AGENT["AI Shopping Agent<br/>(UCP REST / MCP)"]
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

## Live demo and local run (UCP Integrator)

### Live Admin UI

- **URL:** https://admin.207-154-208-228.sslip.io/
- **Account:** `giorgi.dolmazashvili@gmail.com` / `AIHack!@1234`

### Add a store connector in UCP Integrator

1. Sign in to the Admin UI (`https://admin.207-154-208-228.sslip.io/` or locally at `http://localhost:5173` with `admin@local.dev` / `Dev!Passw0rd`).
2. Open **Connector**, choose a template (**Mock shop (Generic REST)** or **WooCommerce**), and create a draft.
3. Under **Connection → Credentials**, store the store's API key (for Mock shop: `mock-shop-api-key` = `mock-shop-dev-key`).
4. Click **Test all operations** (verifies catalog, cart, and order create/cancel), then **Publish**.
5. Under **Payments**, enable the desired handlers (`wallet`, `hosted_page`, `cash_on_delivery`), and under **Agents**, approve incoming AI agent profiles.

See [`docs/connectors/MAPPING.md`](docs/connectors/MAPPING.md) for mapping your own store platform.

### Local run (Docker)

```bash
docker compose up -d --build                                    # API + Worker + Admin UI + Mock Shop
docker compose --profile observability up -d --build            # + OTel Collector, Tempo, Loki, Prometheus, Grafana
```

- **Admin UI:** `http://localhost:5173` (`admin@local.dev` / `Dev!Passw0rd`)
- **UCP API & Swagger:** `http://localhost:8080/.well-known/ucp` · `http://localhost:8080/swagger`
- **Mock Shop:** `http://localhost:5080`

See [`docs/developer-guide.md`](docs/developer-guide.md) for all ports, containerless development, and production settings.

## How the AI solves the task

The AI (Claude or any UCP/MCP agent) handles only what requires judgement:
- understanding free-form requests (in Georgian or English) and deciding which clarifying questions matter based on the live store catalog;
- dynamically searching, comparing products, explaining its choices, and handling error scenarios (declined cards, out-of-stock items, price changes) without scripted flows.

Everything touching security, authorization, pricing, mandates, and payment — agent approval, RFC 9421 signatures, AP2 mandate verification, cart re-validation on `/complete`, rate limiting, and the encrypted vault — runs entirely in **deterministic code**.

**Why UCP + AP2 for Georgia:** global agentic commerce stacks are tied to Stripe/Visa/Mastercard rails, whereas Georgian online stores rely on local bank terminals and diverse platforms (WooCommerce, custom REST). **UCP** decouples the commerce protocol from the payment rail: UCP Integrator onboards a store onto one standard contract while payment settles through the store's own PSP.

## Real vs. mock

| Component | Status |
| --- | --- |
| UCP Integrator API & Worker (`.NET 10`), `/.well-known/ucp`, UCP REST & MCP transport, `/complete`, orders, OAuth Identity Linking, Outbox/Webhooks | **Real** (passes the official UCP conformance suite in CI) |
| Declarative HTTP Connector (JSONPath + Scriban), WooCommerce adapter & PHP companion plugin, React 19 Admin UI (`ka`/`en`) | **Real** |
| Security: two-way RFC 9421 signing, Agent Approval, AP2 mandate verification, AES-GCM Vault, PII encryption, masked Audit Log | **Real** |
| Demo store & payments | **Test/Sandbox.** Reference mock shop (`backend/ucp-integrator-mock-shop`, REST API + payments + webhooks) and sandbox card tokens (WooCommerce dev stack is also tested in CI). No real money or card data anywhere |
| AI model | Not bundled — any UCP/MCP agent (e.g. Claude) connects over UCP REST (`/ucp/v1`) or MCP (`/ucp/mcp`) |

## Technologies, AI models and protocols

| Component | Version | Purpose |
| --- | --- | --- |
| UCP & AP2 | `2026-08-25` / `v0.2` | Commerce protocol (catalog, cart, checkout, `/complete`, fulfillment, discount, orders) & payment mandates |
| MCP (Streamable HTTP, `/ucp/mcp`) | `2025-11-25` | Agent transport |
| RFC 9421 / RFC 9530 / RFC 7638 | — | Two-way HTTP signatures (ES256 / Ed25519), `Content-Digest`, JWK thumbprints |
| .NET, ASP.NET Core, EF Core, Dapper, BouncyCastle, Scriban, JsonPath.Net | `10.0` | UCP Integrator API, Worker & Mock Shop (Clean Architecture) |
| PostgreSQL, Redis, RabbitMQ | — | Database, cache, Outbox & Order Webhooks |
| React, TypeScript, Vite, Tailwind, TanStack | `React 19` | Admin UI (`ka` / `en`) |
| PHP / WooCommerce Plugin | `PHP 8.1+` | Companion plugin for WooCommerce stores |
| Docker Compose, Caddy, OpenTelemetry, Grafana, Prometheus, Tempo, Loki, k6 | Caddy `2.10` | Deployment, automatic HTTPS, observability & load testing |
| Claude (Anthropic) | — | Example shopping AI agent (tool calling over MCP) |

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

## Further documentation

- **UCP Integrator:** [Developer guide](docs/developer-guide.md) · [Plan](docs/PLAN.md) · [ADRs](docs/adr/) · [Connector mapping](docs/connectors/MAPPING.md) · [Merchant onboarding](docs/runbooks/merchant-onboarding.md) · [VPS runbook](docs/runbooks/deploy-vps.md) · [Threat model](docs/security/threat-model.md) · [Performance baseline](docs/performance/baseline.md) · [Georgia e-commerce research](docs/research/georgia-ecommerce-market/REPORT.md)
- **Demo & languages:** [Demo video (MP4)](docs/demo-video/ucp-integrator-demo-ka.mp4) · [ქართული README](README.md)
