# UCP Integrator & AI Connector

> 🇬🇪 [ქართული ვერსია (ძირითადი)](README.md) · 🇬🇧 English

An end-to-end agentic commerce and payment platform for Georgian e-commerce — built for the **GAIA National AI Hackathon 2026 (December 2026)**.

This repository combines two decoupled components connected via **UCP (`2026-08-25`)** and two-way **RFC 9421** HTTP message signatures:
- **UCP Integrator** (merchant side) — a single-tenant gateway that exposes any existing e-commerce store (WooCommerce or custom REST) to AI shopping agents via the **Universal Commerce Protocol** (`2026-08-25`) with **AP2** payment mandates, keeping the store as the source of truth for catalog, cart, prices, stock, orders, and payment.
- **AI Connector (`backend/ucp-connector/`)** (shopper & agent side) — an MCP gateway that shoppers add to claude.ai (or another MCP client) as a custom connector. In chat, Claude searches the store's UCP catalog, asks only what matters, and renders an in-chat offer card (1–3 options). The shopper presses **Accept** themselves; the store creates the order and charges the card through its PSP. Claude never sees card details, address, name, email, or phone, and cannot pay on its own.

![The problem: every store speaks its own dialect](docs/images/readme-problem.png)

![The solution: one gateway for every platform](docs/images/readme-solution.png)

![How it works: one order, end to end](docs/images/readme-flow.png)

Demo video (2 min, Georgian): [`docs/demo-video/`](docs/demo-video/README.md)

## System design and architecture

The agent (Claude or another MCP client), shopper MCP gateway (`backend/ucp-connector/`), merchant UCP integrator (`backend/ucp-integrator-api/`), and store platform + PSP are strictly separated. Everything touching money, authorization, or personal data runs with deterministic logic outside the LLM.

```mermaid
flowchart LR
    subgraph Shopper["Shopper"]
        C["Claude on claude.ai<br/>or another MCP client"]
        K["Offer card<br/>MCP App in chat"]
        B["Browser"]
    end

    subgraph Connector["AI Connector (backend/ucp-connector/ · Python)"]
        MCP["MCP server<br/>/mcp/&lt;token&gt;"]
        SVC["Shopping service<br/>offers, checkout, Accept"]
        V[("Vault<br/>AES-GCM")]
        WEB["Platform UI<br/>addresses, cards, purchases"]
        MC["UCP client<br/>RFC 9421 two-way signing"]
    end

    subgraph Integrator["UCP Integrator (.NET 10 + React 19)"]
        UAPI["UCP API<br/>/.well-known/ucp · /ucp/v1 · MCP · OAuth"]
        ENG["Connector Engine<br/>Declarative REST · WooCommerce · AP2"]
        WRK["Worker + RabbitMQ<br/>Outbox · Order Webhooks"]
        IDB[("Postgres + Redis")]
        AUI["Admin UI<br/>(ka / en)"]
    end

    STORE["Online Store + PSP<br/>WooCommerce / Mock Shop"]

    C -->|"tools, labels only"| MCP
    K -->|"Accept: app-only tool + one-time token"| MCP
    MCP --> SVC
    SVC --> V
    SVC -->|"PII and card token filled in server-side"| MC
    MC <-->|"signed UCP: catalog, checkout, /complete, orders"| UAPI
    B --> WEB --> SVC & V

    UAPI --> ENG --> STORE
    UAPI --> IDB
    UAPI --> WRK
    WRK --> IDB
    AUI --> UAPI
```

1. **Store onboarding (UCP Integrator):** the merchant admin configures a connector (Generic REST or WooCommerce) in the Admin UI, enables the wallet payment handler, and approves trusted AI agent `/.well-known/ucp` profiles.
2. **Shopper setup (AI Connector):** the shopper registers on the `backend/ucp-connector/` platform, saves addresses and sandbox cards (storing only the payment token), and receives a personal connector URL `https://<host>/mcp/<token>`.
3. **Search and offer:** in chat, Claude searches the store's UCP catalog, asks only what matters for the item (size, material, budget), and calls `propose_options` with 1–3 products. The gateway prepares a real UCP checkout for each, injecting buyer and address details server-side.
4. **Human-in-the-loop approval and `/complete`:** options appear on an in-chat MCP App card. **Accept** is an app-only tool (`visibility: ["app"]`) requiring a one-time token invisible to the model. On Accept, the gateway re-fetches the checkout; if price and items are unchanged, it calls the integrator's `POST /checkout-sessions/{id}/complete` with the wallet card token. The store creates the order and charges through its PSP; the other checkouts are cancelled.
5. **Order status and audit:** `get_purchase_status` reads the store's order (`GET /orders/{id}`: line items, fulfillment events, cancellations, refunds). Every UCP request and response is mutually signed with RFC 9421, and agent traffic and audit logs are visible in the UCP Integrator Admin UI.

## How the AI solves the task

The AI (Claude or another MCP client) handles only what requires judgement:
- interpreting free-form requests (in Georgian or English) and deciding which clarifying questions matter based on live store catalog data;
- dynamically searching, comparing products, and selecting 1–3 options with a clear reason for each;
- adapting to error scenarios (declined card, unavailable item, price change) without scripted flows.

Personal data, card tokens, Accept authorization, two-way RFC 9421 signatures, AP2/UCP contract validation, and payment execution all run in **deterministic code** outside the LLM.

**Why UCP + MCP for Georgia:** global agentic commerce stacks are coupled to Stripe/Visa/Mastercard rails. **UCP** decouples commerce (catalog, checkout, fulfillment, discounts, orders, signed requests) from the payment rail: `ucp-integrator` brings any Georgian store onto UCP, and `backend/ucp-connector/` connects it to Claude while the store settles through its own PSP.

## Real vs. mock

| Component | Status |
| --- | --- |
| UCP Integrator API & Worker (`.NET 10`), `/.well-known/ucp`, UCP REST & MCP transport, `/complete`, orders, OAuth Identity Linking, Outbox/Webhooks | **Real** (runs the official UCP conformance suite in CI) |
| Declarative HTTP Connector, WooCommerce adapter & PHP companion plugin, React 19 Admin UI (ka/en) | **Real** |
| AI Connector (`backend/ucp-connector/`): MCP server (Streamable HTTP), MCP App offer card, AES-GCM Vault, two-way RFC 9421 signing, `/.well-known/ucp` profile | **Real** |
| Store behind the integrator | Reference mock shop (`backend/ucp-integrator-mock-shop`, REST API + payments + webhooks) and WooCommerce dev stack in CI |
| Payments | **Sandbox.** Test cards tokenize into sandbox payment tokens; the integrator's wallet handler passes the token to the store's payment step (`4000 0000 0000 0002` triggers a decline). No real card data anywhere |
| AI model | Shopper's own Claude on claude.ai via custom connector (no extra LLM judge is used) |

## Technologies, AI models and protocols

| Component | Version | Purpose |
| --- | --- | --- |
| Claude (Anthropic) | claude.ai | Shopping agent (Tool Calling, Custom Connector) |
| UCP & AP2 | 2026-08-25 / v0.2 | Merchant protocol (catalog, checkout, `/complete`, fulfillment, discount, orders) & payment mandates |
| MCP & MCP Apps (`io.modelcontextprotocol/ui`) | 2026-01-26 | Agent connector protocol and in-chat offer card |
| RFC 9421 / RFC 9530 / RFC 7638 | — | Two-way HTTP signatures, `Content-Digest`, JWK thumbprints |
| .NET, ASP.NET Core, EF Core, Dapper | 10.0 | UCP Integrator API, Worker & Mock Shop (Clean Architecture) |
| PostgreSQL, Redis, RabbitMQ | — | UCP Integrator database, cache, outbox & order webhooks |
| React, TypeScript, Vite, Tailwind, TanStack | React 19 | UCP Integrator Admin UI (Georgian & English) |
| PHP / WooCommerce Plugin | PHP 8.1+ | Companion plugin for WooCommerce stores |
| Python, `uv`, FastAPI, Uvicorn, MCP SDK, `httpx2`, `cryptography`, SQLite | 3.13 / 0.12 / 0.165 / 2.3 | `backend/ucp-connector/` MCP gateway, AES-GCM Vault & UCP client |
| Docker Compose, Caddy, OpenTelemetry, Grafana, k6 | Caddy 2.10 | Local & VPS deployment, automatic HTTPS, logs/traces/metrics |

## Setup and run

### 1. Run UCP Integrator (merchant side)

Prerequisite: Docker.

```bash
docker compose up -d --build
```

1. Open the Admin UI at `http://localhost:5173` and sign in with `admin@local.dev` / `Dev!Passw0rd`.
2. Open **Connector**, keep the **Mock shop (Generic REST)** template, and create a draft.
3. Under **Connection → Credentials**, add `mock-shop-api-key` with value `mock-shop-dev-key`.
4. Click **Test all operations**, then **Publish**. Enable the **wallet** payment handler.
5. The UCP API is now live at `http://localhost:8080` (`/.well-known/ucp`).

See [docs/developer-guide.md](docs/developer-guide.md) for all ports, observability profile, WooCommerce setup, and containerless development.

### 2. Set up and run AI Connector (`backend/ucp-connector/`)

`backend/ucp-connector/` is a Python MCP gateway that requires the integrator's URL (`GATEWAY_MERCHANT_URL`) and a public HTTPS URL on port 443 (for claude.ai and for the integrator to fetch the agent's `/.well-known/ucp` profile).

#### Local (`uv`)

```bash
cd backend/ucp-connector
cp .env.example .env
# Edit .env:
# GATEWAY_PUBLIC_BASE_URL=https://<your-public-host>
# GATEWAY_MERCHANT_URL=http://127.0.0.1:8080          # or the integrator's public HTTPS URL
# GATEWAY_ENCRYPTION_KEY=<32 random bytes base64url — command is in the file>
uv sync
uv run --env-file .env gateway                        # 127.0.0.1:8787
```

#### Docker Compose (single-host automatic HTTPS)

```bash
cd backend/ucp-connector
# Create .env next to compose.yaml: PUBLIC_HOST, GATEWAY_ENCRYPTION_KEY, MERCHANT_URL
docker compose up -d --build
```

#### Approve the agent and connect Claude

1. **Approve agent in UCP Integrator:** in the UCP Integrator Admin UI (`http://localhost:5173`), approve the AI Connector agent (appears after its first request) and ensure the wallet payment handler is enabled.
2. **Register on AI Connector:** open the platform (`http://127.0.0.1:8787` or your HTTPS domain), register, and add an address and sandbox cards.
3. **Connector URL:** generate the connector URL on the dashboard (`https://<host>/mcp/<token>`).
4. **Add to claude.ai:** **Settings → Connectors → Add custom connector** and paste the URL.
5. **Run the demo:** enable the connector in a chat and follow [backend/ucp-connector/docs/demo/scenarios.md](backend/ucp-connector/docs/demo/scenarios.md). View orders and agent traffic in the UCP Integrator Admin UI.
6. **Run tests:** `cd backend/ucp-connector && uv run pytest`.

See [backend/ucp-connector/docs/deployment.md](backend/ucp-connector/docs/deployment.md) and [backend/ucp-connector/docs/security.md](backend/ucp-connector/docs/security.md) for all environment variables, Azure VM deployment, and the full security model.

## Error scenarios

| Situation | What happens |
| --- | --- |
| Integrator has not approved the agent (`403`) | Tools return `merchant_not_approved`; approve the agent in the integrator Admin UI |
| Store rate limits (`429`) | Retried using `Retry-After` (capped at 10 s), up to 3 attempts |
| Forged or missing RFC 9421 signature | Rejected on both sides; tool returns `blocked` |
| Item ID not from this user's searches | Refused with `unknown_id` |
| Store cannot prepare checkout or rejects wallet tokens | Option is dropped (`not_ready`, `no_wallet_payment`) and its checkout is cancelled |
| Accept without the card's one-time token | Refused with `bad_accept_token` |
| Price or items changed before Accept | Nothing charged; card shows updated total and asks again |
| Card declined by store/PSP | `declined` with the store's reason; offer remains open |
| Store redirects shopper to hosted payment page (Escalation / 3DS) | `requires_action` with the store's `continue_url` |
| Double Accept or lost `/complete` response | Single order: `idempotency_key` is the purchase ID, and repeating `/complete` returns the same order |
| Order webhook delivery failure (UCP Integrator) | Worker delivers from Outbox via RabbitMQ with retries and polling fallback |

## Trade-offs

- **Store stays source of truth:** UCP Integrator does not mirror catalogs or stock — avoiding price drift at the cost of depending on store API latency (mitigated with Redis caching).
- **Offer card trusts host isolation:** relies on claude.ai keeping `visibility: ["app"]` tools and `_meta` away from the model; clients without MCP Apps fall back to the platform offer page with login and CSRF.
- **Judgement over fixed forms:** Claude decides what to ask from live catalog data; all options remain visible on the card before Accept.
- **Path token instead of OAuth 2.1 in AI Connector:** works with claude.ai immediately; a leaked URL can be revoked and regenerated on the dashboard.
- **Single SQLite file in `ucp-connector` and sandbox tokens:** simple for local/hackathon demos; production requires PSP/network tokens and AP2 mandates.

## Scaling

- **UCP Integrator (merchant side):** each store deploys as an isolated single-tenant instance (VPS/Docker/K8s) with Postgres, Redis, RabbitMQ, and Worker; OpenTelemetry metrics/traces and k6 load tests (`perf/`) are built in.
- **AI Connector (shopper side):** move from SQLite to PostgreSQL and run multiple instances behind a load balancer in stateless MCP mode.
- **Key management:** store RFC 9421 signing keys in a KMS/HSM and rotate via `keys[]` (the integrator re-fetches our profile on an unknown `kid`).
- **More stores and real payments:** dynamically connect any UCP merchant, add OAuth 2.1 for connectors, and plug in real Georgian PSP (TBC/BOG) tokens and AP2 mandates.

## Further documentation

- **UCP Integrator:** [Developer guide (ports, accounts, dev setup)](docs/developer-guide.md) · [Plan](docs/PLAN.md) · [ADRs](docs/adr/) · [Connector mapping](docs/connectors/MAPPING.md) · [Merchant onboarding](docs/runbooks/merchant-onboarding.md) · [VPS runbook](docs/runbooks/deploy-vps.md) · [Threat model](docs/security/threat-model.md) · [Georgia e-commerce research](docs/research/georgia-ecommerce-market/REPORT.md)
- **AI Connector (`backend/ucp-connector/`):** [AI Connector README](backend/ucp-connector/README.md) · [Security model & MCP tools](backend/ucp-connector/docs/security.md) · [Deployment & configuration](backend/ucp-connector/docs/deployment.md) · [Demo scenarios](backend/ucp-connector/docs/demo/scenarios.md)
- **Demo & languages:** [Demo video (2 min)](docs/demo-video/README.md) · [ქართული README](README.md)
