# ADR-0003: The platform is the source of truth; the integrator keeps a thin session
Status: Accepted (Q15, Q27)

## Context
Prices and stock can change while a checkout session is open. The integrator must not answer from stale copies.

## Decision
Cart, prices, stock, orders and payment live on the platform, and every UCP call re-reads the platform cart. The integrator stores only the protocol state the platform can't hold:
- the `ucpId` ↔ platform cart/order references
- the UCP status
- the hash of the last signed checkout
- the `continue_url`
- the agent and linked identity
- idempotency keys (in Redis)

A **server-side cart API is a required capability** of the contract.

## Consequences
Answers are always fresh, at the cost of extra upstream calls (catalog reads are cached briefly; carts are never cached). Platforms without a cart API need a code adapter or companion plugin.
