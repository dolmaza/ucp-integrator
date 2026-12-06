# Spec 0002: Briefs, offers and several merchants

Status: ready to build · Written 5 December 2026 · Amends [spec 0001](0001-claude-connector-shopping-gateway.md). Where the two disagree, this spec wins. Everything 0001 says that this spec does not change still holds.

## Why

Testing with Claude showed that shopping instructions don't belong on the platform. What to buy changes every time, and the details that matter depend on the product: a shoe needs a size, a laptop needs specifications. "Buy me a red book" must not be enough to spend money.

The shopper wants to state what they want in the chat, see up to three concrete options from different shops, and press Accept on one. Payment then finishes without visiting any shop's website, and without a second login.

## Decisions

### What lives where

- **Platform (static):** delivery addresses, cards, and the mandate. The shopper sets them once.
- **Chat (per purchase):** what to buy, its details, and the budget for this purchase.
- The platform's "instructions" page and `instructions` field are removed.
- The agent sees product listings, prices, the brief, address and card **labels**, and the mandate limits. It never sees an address, a card number, a card token, a card ID, a name, an email, a phone number or an ID number.

### Briefs

A **brief** is Claude's record of what the shopper agreed to in the chat for one purchase. Claude decides what to ask: it reads the stores' own categories, variants and specifications, and asks about whatever tells the candidates apart (size for shoes and clothing, specifications for electronics, edition and language for books, and so on). There is no fixed requirements list in code. This was decided after testing; a deterministic per-category gate was tried and dropped as too rigid.

- **Fields:** `description`, `details` (key/value pairs Claude and the shopper agreed, any keys), `budget` (tetri), `quantity`, optional `address_label`, optional `card_label`.
- The gateway checks only objective facts: a non-empty description, a positive budget within the mandate's per-purchase cap and remaining budget, quantity 1–10, and that the address and card labels (or the defaults) belong to the shopper. Anything else is Claude's judgement. The shopper sees the brief on the Accept card before paying.
- The server instructions set the behaviour: never buy on a vague request; look at the store's product data before deciding what to ask; ask only what matters for this product; confirm budget, quantity, address and card names; submit the brief only after the shopper agrees.
- A ready brief is immutable. Claude submits a new one to change anything.
- `propose_options` requires a ready brief. Search and product detail don't, so Claude can browse before it knows what to ask.

### Several merchants

- The gateway has a **merchant registry** from configuration: `GATEWAY_MERCHANTS=id=base_url,id=base_url`. It replaces `MERCHANT_BASE_URL`.
- Each merchant has its own client, verified profile and keys. Each merchant approves our agent separately, against the same agent profile.
- `search_products` fans out to every merchant in parallel. One merchant failing does not fail the search; its error is reported per merchant.
- Merchant-scoped ids: tool arguments carry `merchant` plus the merchant's own `item_id`. Provenance records ids per merchant.
- The mandate applies across all registered merchants. Its "allowed merchant" field is removed.
- For the demo: the teammate's merchant plus stand-in merchants with different catalogs and prices.

### Offers and the Accept card

- `propose_options(brief_id, options)` takes 1–3 options, each with `merchant`, `item_id`, `quantity`, `why`, and optional `fulfillment_option_id` and `discount_codes`.
- For each option the gateway creates a checkout at that merchant with the shopper's buyer and address details filled in server-side. It selects the chosen delivery option, or the cheapest if none is given. Each option ends as either **valid** or **dropped** with a reason:
  - `not_ready`: the checkout isn't `ready_for_complete`
  - `over_brief_budget`
  - a mandate reason: `over_per_purchase_cap`, `over_budget`, `mandate_expired`, `category_not_allowed`, `category_unknown`, `currency_not_gel`, `no_mandate`
- The result is an **offer**: the brief, the valid options and the dropped ones. If no option is valid, there is no offer and the reasons come back.
- The offer is shown in an **MCP App card** in the chat (`ui://gateway/offer.html`). The card shows what the shopper is looking for, the budget, and for each option the title, variant, unit price, quantity, delivery, discounts, total, shop and Claude's reason, plus the address label and card label.
- **Accept** and **Reject** are app-only tools (`_meta.ui.visibility: ["app"]`), so the model cannot call them. Accept also requires a one-time token that is sent only in the tool result's `_meta`, which the card receives and the model does not.
- **On Accept:**
  1. The gateway re-fetches that option's checkout.
  2. If its content hash or total changed, it does not charge. The option is marked `changed`, its view and hash are updated, and a new accept token is issued. The card shows the new total and needs another Accept.
  3. Otherwise it re-checks the mandate and charges the card. The outcome is `paid`, `declined` (with the reason), or `requires_action` with the 3-D Secure link.
  4. The other options' checkouts are cancelled at their merchants.
- Clients without MCP Apps get a platform link, `/offers/<id>`, with the same card behind login and CSRF.
- `purchase`, `start_checkout`, `update_checkout`, `cancel_checkout`, approvals and the approvals pages are removed. `get_purchase_status` and `list_purchases` stay.

### Mandate and policy

- The autonomous threshold and auto-pay are removed. Every payment needs the shopper's Accept.
- The mandate is hard caps only: total budget, per-purchase cap, optional categories, expiry. Anything outside it is refused with the reason; the shopper raises the limit on the platform.
- `policy.decide` returns `allowed` or `refused(reasons)`. It runs at brief time (budget), at offer time (each option's real total) and at accept time (again, since spend may have changed).

### Event log

- New event types: `brief_submitted` (status and any problems), `offer_created`, `option_dropped`, `offer_accepted`, `option_changed`, `offer_rejected`.
- `approval_*` events are gone.
- The checker's payment invariant becomes: no payment without an `offer_accepted` for that offer option.

### Trust trade-off

The Accept card runs inside claude.ai. We rely on the host to fire app-only tools only from the card, and on the token staying out of model context. If either fails, the worst case is that one of the at most three options the shopper asked for gets bought, within the mandate's hard caps. The platform page `/offers/<id>` stays as a fallback that doesn't depend on the host.

## Testing

Same seams as spec 0001.

- **Seam 1 (MCP end to end, two fake merchants):**
  - A brief with a budget over the mandate, or an unknown label, is rejected.
  - Proposing options needs a ready brief.
  - Search spans both merchants.
  - Options are built and an over-budget option is dropped.
  - The model-visible tool list contains no accept tool.
  - Accept with the token pays; a wrong or missing token is refused.
  - Accepting twice charges once.
  - A price change between offer and accept charges nothing and re-issues the option.
  - Declined, 3-D Secure and flaky cards behave as before.
  - The other options' checkouts are cancelled.
  - Personal data never appears in a tool result or the event log.
- **Seam 3 (platform):** the offer fallback page with login, CSRF and accept; refund; cards; addresses; a mandate without a threshold.
