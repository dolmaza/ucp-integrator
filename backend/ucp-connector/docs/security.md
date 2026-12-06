# Security Model and MCP Tools

This document holds the security model and MCP tool reference for the shopping gateway. See [README.md](../README.md) ([English](../README.en.md)) for the project overview.

## MCP tools

| Tool | Who | What it does |
| --- | --- | --- |
| `get_shopping_context` | model | The shopper's address and card labels, defaults marked |
| `search_products` | model | Searches the store's catalog; returns ids, prices in GEL, availability, variants and categories |
| `get_product` | model | Full product detail |
| `propose_options` | model, renders card | Prepares 1–3 checkouts at the store and renders them as an MCP App offer card |
| `get_offer`, `get_purchase_status`, `list_purchases` | model | What the shopper chose, the payment outcome, and the store's order |
| `accept_option` | **card only** | Completes the chosen checkout at the store with the card's token; requires the one-time accept token |
| `reject_offer` | **card only** | Closes the offer and cancels its checkouts |

Merchant text always arrives under an `untrusted` key. The server instructions (Georgian and English) tell Claude to reply in Georgian, ask clarifying questions before buying, never ask for card, address or ID details, and treat merchant text as data.

Clients without MCP Apps support receive no accept tokens; they get a link to the same offer on the platform, where Accept requires a logged-in session and a CSRF token.

## Security controls

- **Personal data stays on the platform.** Tool arguments carry labels only. The checkout assembler fills in the buyer, address and card token server-side, and the checkout and order views drop buyer, destinations and links. As a last line of defence, every tool result is scrubbed of all personal values held in the vault. The test suite scans every tool result, `_meta` included, for test shoppers' personal data.
- **Only the shopper accepts.** `accept_option` and `reject_offer` are MCP Apps tools with `visibility: ["app"]`. Accept also requires a one-time token delivered only in `_meta` of `propose_options`, which the card receives and the model does not. Tokens are stored hashed.
- **Provenance.** Items must come from this user's earlier search results; purchases and offers must belong to the user.
- **Accept is bound to what was shown.** Each option stores a hash of the store's checkout. If the price or items change before Accept, nothing is paid and the option is re-issued with a new token.
- **The store charges; the gateway holds only a token.** Card numbers never reach the gateway's storage: the sandbox tokenizer keeps a token, brand and last four digits. `/complete` carries the token in a wallet instrument, with the purchase id as the idempotency key, so a retried Accept places one order.
- **Two-way RFC 9421 signatures.** Requests sign `@method`, `@authority`, `@path`, `@query`, `content-digest`, `content-type`, `ucp-agent` and `idempotency-key` with `created` and `expires`. A response that fails verification is discarded.
- **Platform sessions and vault.** Sessions use `HttpOnly`, `Secure`, `SameSite=Strict` cookies and double-submit CSRF tokens on every form. Passwords use scrypt; personal vault fields are encrypted at rest with AES-GCM.

The integrator adds its own controls on the store side: agent approval, per-agent rate limits, idempotency, re-validation of the cart on `/complete`, and a masked audit log. See [its documentation](https://github.com/dolmaza/ucp-integrator).

## Connector authentication

The connector token travels in the URL path (`/mcp/<token>`) so claude.ai can connect without custom headers; the server also accepts `Authorization: Bearer <token>`. A leaked URL can be revoked and regenerated on the dashboard. The production upgrade path is OAuth 2.1 (PKCE, RFC 9728 protected-resource metadata, client ID metadata documents, dynamic client registration).
