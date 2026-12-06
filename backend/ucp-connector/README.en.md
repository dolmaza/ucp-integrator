# Claude Connector Shopping Gateway

> 🇬🇪 [ქართული ვერსია (ძირითადი)](README.md) · 🇬🇧 English

A UCP shopping agent that connects Claude to a Georgian store through the [UCP integrator](https://github.com/dolmaza/ucp-integrator). Built for the **GAIA National AI Hackathon 2026 (December 2026)**.

The integrator is the product: it puts any store on the Universal Commerce Protocol. This gateway shows it in real use. A Georgian shopper adds the gateway to claude.ai as a custom connector. In chat, Claude searches the store over UCP, asks what matters, and shows an offer card with 1–3 options. The shopper presses **Accept**; the store places the order and its payment provider charges the card. Claude never sees the shopper's card, address, name, email or phone, and cannot pay on its own.

## System design and architecture

The agent (Claude), the gateway (the UCP platform) and the store (the UCP integrator in front of the shop) are separate. Everything that touches money or personal data runs in deterministic code outside the LLM.

```mermaid
flowchart LR
    subgraph Shopper["Shopper"]
        C["Claude on claude.ai"]
        K["Offer card<br/>MCP App in the chat"]
        B["Browser"]
    end
    subgraph Gateway["Gateway (UCP platform, one Python process)"]
        MCP["MCP server<br/>/mcp/&lt;token&gt;"]
        SVC["Shopping service<br/>offers, checkout assembly, Accept"]
        V[("Vault<br/>AES-GCM")]
        WEB["Platform UI<br/>addresses, cards, purchases"]
        MC["UCP client<br/>RFC 9421 two-way signing"]
    end
    subgraph Store["Store"]
        UI["UCP integrator<br/>/ucp/v1"]
        SHOP["Shop platform + PSP"]
    end

    C -->|"tools, labels only"| MCP
    K -->|"Accept: app-only tool + one-time token"| MCP
    MCP --> SVC
    SVC --> V
    SVC -->|"PII and card token filled in server-side"| MC
    MC <-->|"signed UCP: catalog, checkout, /complete, orders"| UI
    UI --> SHOP
    B --> WEB --> SVC & V
```

1. **Once, on the platform:** the shopper registers, saves delivery addresses and sandbox cards (only a payment token is kept), and gets a personal connector URL `https://<host>/mcp/<token>`.
2. **Search and clarify:** Claude searches the store's UCP catalog and asks only what matters for the item (size, material, budget). It never buys on a vague request.
3. **Offer:** Claude calls `propose_options` with 1–3 items. The gateway creates a real UCP checkout for each, filling in the buyer and address server-side and picking the cheapest delivery. An option is dropped if the store can't make it ready or takes no wallet token.
4. **Accept and payment:** the card's **Accept** is an app-only tool (`visibility: ["app"]`) that needs a one-time token the model never sees. On Accept the gateway re-reads the checkout; if the price or items changed, nothing is paid. Otherwise it calls the integrator's `POST /checkout-sessions/{id}/complete` with a wallet instrument carrying the card's token. The store places the order and charges through its PSP; the other options' checkouts are cancelled.
5. **Order status:** `get_purchase_status` reads the store's order (`GET /orders/{id}`): lines, shipment events, cancellations and refunds.

Every UCP request and response is signed with RFC 9421. The integrator approves our agent profile (`/.well-known/ucp`) before it answers. See [docs/security.md](docs/security.md) for the security model and MCP tool reference.

## How the AI solves the task

Claude handles only the parts that need judgement:
- reading a free-form request (Georgian or English) and deciding which questions matter for this store's catalog;
- comparing products and picking 1–3 options, with a reason for each;
- handling what goes wrong (a declined card, an item the store can't prepare) without scripted flows.

Personal data, the card token, Accept and the UCP signatures are handled by **deterministic code**.

**Why UCP for Georgia:** global agentic-commerce flows are tied to Stripe/Visa/Mastercard rails. **UCP** separates commerce (catalog, checkout, fulfillment, orders, signed requests) from the payment rail. The integrator puts an existing Georgian shop on UCP, and any UCP agent, this gateway included, can then sell from it with the shop's own PSP.

## Real vs. mock

| Component | Status |
| --- | --- |
| UCP integrator (catalog, checkout, `/complete`, orders, agent approval) | **Real**, the teammate's [ucp-integrator](https://github.com/dolmaza/ucp-integrator) |
| UCP `2026-08-25` client, RFC 9421 two-way signing, our `/.well-known/ucp` profile | **Real** |
| MCP server (Streamable HTTP), MCP App offer card, connector-token auth | **Real** |
| Vault (AES-GCM, scrypt) | **Real** |
| Shop behind the integrator | The integrator's mock shop |
| Payments | **Sandbox.** Test cards become payment tokens; the integrator's wallet handler passes the token to the shop's payment step. `4000 0000 0000 0002` becomes the token the mock shop declines |
| AI model | The shopper's own Claude on claude.ai via a custom connector |

## Technologies, AI models and protocols

| Component | Version | Purpose |
| --- | --- | --- |
| Claude (Anthropic) | claude.ai | Shopping agent (tool calling, custom connector) |
| UCP | 2026-08-25 | Store protocol: catalog, checkout, fulfillment, discount, order |
| MCP & MCP Apps (`io.modelcontextprotocol/ui`) | 2026-01-26 | Agent connector and in-chat offer card |
| RFC 9421 / RFC 9530 / RFC 7638 | — | Two-way HTTP signatures, `Content-Digest`, JWK thumbprints |
| Python & `uv` | 3.13 / 0.12 | Runtime and dependency management |
| FastAPI, Starlette, Uvicorn, Jinja2 | 0.165 / 1.10 / 0.54 / 3.1 | Platform web UI and ASGI server |
| MCP Python SDK (`mcp`), `httpx2`, Pydantic | 2.3 / 2.16 / 2.14 | MCP server and apps, UCP HTTP client, schema validation |
| `cryptography`, SQLite | 50.0 / stdlib | ES256 signing, AES-GCM vault, storage |
| Docker Compose, Caddy | — / 2.10 | Single-host stack with automatic HTTPS |
| `pytest`, `anyio` | 9.2 / 4.16 | Test suite |

## Setup and run

The gateway needs the integrator's base URL (`GATEWAY_MERCHANT_URL`), and the integrator needs a wallet payment handler switched on.

### 1. Local (`uv`)

Requires Linux/macOS, [uv](https://docs.astral.sh/uv/), and a public HTTPS URL on port 443 for claude.ai and for the integrator to fetch our profile.

```bash
cp .env.example .env
# set GATEWAY_PUBLIC_BASE_URL, GATEWAY_MERCHANT_URL and GATEWAY_ENCRYPTION_KEY
uv sync
uv run --env-file .env gateway        # 127.0.0.1:8787
```

### 2. Docker Compose (single-host HTTPS stack)

```bash
# .env next to compose.yaml: PUBLIC_HOST, GATEWAY_ENCRYPTION_KEY, MERCHANT_URL
docker compose up -d --build
```

### 3. Connect Claude and run the demo

1. In the integrator's admin, approve our agent (it appears after the first request) and enable the wallet payment handler.
2. Open the platform, register, and add an address and sandbox cards.
3. Generate the connector URL on the dashboard.
4. In claude.ai: **Settings → Connectors → Add custom connector** and paste the URL.
5. Follow [docs/demo/scenarios.md](docs/demo/scenarios.md). Show the orders and agent traffic in the integrator's admin.
6. Run tests: `uv run pytest`.

See [docs/deployment.md](docs/deployment.md) for environment variables, Azure VM deployment and the smoke script.

## Error scenarios

| Situation | What happens |
| --- | --- |
| The integrator hasn't approved our agent | Tools answer `merchant_not_approved`; approve it in the integrator's admin |
| Rate limited (`429`) | Retried using `Retry-After` (capped at 10 s), up to 3 attempts |
| Forged or missing store signature | The response is discarded; the tool answers `blocked` |
| Item ID that didn't come from this user's searches | Refused with `unknown_id` |
| The store can't make a checkout ready, or takes no wallet token | That option is dropped (`not_ready`, `no_wallet_payment`) and its checkout cancelled |
| Accept without the card's one-time token | Refused with `bad_accept_token` |
| Price or items changed before Accept | Nothing is paid; the card shows the new total and asks again |
| Card declined | `declined` with the store's reason; the offer stays open |
| The store sends the shopper to its payment page | `requires_action` with the store's link |
| Double Accept or a lost `/complete` answer | One order: the idempotency key is the purchase id, and completing a completed checkout returns the same order |

## Trade-offs

- **The offer card trusts host isolation:** it relies on claude.ai keeping `visibility: ["app"]` tools and `_meta` away from the model. The platform's offer page, behind login and CSRF, is the fallback for clients without MCP Apps.
- **Judgement over fixed forms:** Claude decides what to ask from live catalog data, which works for any category but may miss a minor detail; the shopper sees every option on the card before Accept.
- **One process, one SQLite file:** simple to run and demo; does not scale horizontally as-is.
- **Path token instead of OAuth 2.1:** works with claude.ai today; a leaked URL is a leaked credential, mitigated by revoke and regenerate on the dashboard.
- **Sandbox tokens:** the token is a placeholder the mock shop accepts. A real deployment needs a token the store's PSP can redeem.

## Scaling

- **Storage:** move from SQLite to PostgreSQL.
- **Horizontal instances:** several gateway instances behind a load balancer with stateless MCP.
- **Key management:** signing keys in a KMS/HSM, rotated through `keys[]` (the integrator re-fetches our profile on an unknown `kid`).
- **More stores:** each store runs its own UCP integrator; the gateway talks to any UCP business.
- **Production payments:** network or PSP tokens instead of sandbox tokens, and AP2 mandates for agent-initiated payments.

## Further documentation

- [Security model and MCP tools](docs/security.md)
- [Deployment, configuration and repository map](docs/deployment.md)
- [Demo scenarios](docs/demo/scenarios.md)
- [UCP integrator](https://github.com/dolmaza/ucp-integrator)
- [ქართული README](README.md)
