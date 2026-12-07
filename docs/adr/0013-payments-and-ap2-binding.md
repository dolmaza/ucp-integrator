# ADR-0013: Complete Checkout, payment paths and the AP2 binding
Status: Accepted (Phase 5). Builds on ADR-0004, ADR-0005 and ADR-0006.

## Context
ADR-0004 decided to re-validate the cart on `/complete`. ADR-0005 decided the platform takes every payment, and ADR-0006 put guardrails on saved cards. Phase 5 builds them against UCP `2026-08-25`, which leaves these choices to the business:
- how `merchant_authorization` is formed;
- what an AP2 checkout mandate must prove;
- how a completion that the platform finishes later is reported;
- what a checkout is once its cart has become an order.

## Decision
**AP2 binding (`dev.ucp.common.payment.ap2_mandate`, `vp_formats_supported: dc+sd-jwt`).**
- **Signing the checkout.** When AP2 is negotiated, every checkout response carries `ap2.merchant_authorization`. It is a detached ES256 JWS (`header..signature`) over the RFC 8785 (JCS) bytes of the checkout without `ap2`. The key is the business signing key that `/.well-known/ucp` publishes (ADR-0012).
- **Mandate required.** When AP2 is negotiated, `/complete` without `ap2.checkout_mandate` is refused with `mandate_required`. Without AP2, the mandate is not required (amended 7 December 2026, below: AP2 is remembered on the checkout, and a store can require the mandate per payment path).
- **Verifying the mandate** (`CheckoutMandateVerifier`).
  - The root SD-JWT must be signed by a key from the agent profile's `keys[]`. An unknown `kid` forces one profile refresh. `x5c` is refused.
  - A chain has at most two tokens: the open mandate, then a key-binding hop that closes it. Hop `typ` is `kb+sd-jwt` (the last hop) or `kb+sd-jwt+kb` (an intermediate one, carrying `cnf`).
  - Each hop is bound to the hop before it by `sd_hash` or `issuer_jwt_hash`, and is signed by the key the previous hop confirmed (`cnf.jwk`).
  - Each hop must disclose exactly one `delegate_payload` item. A disclosure must not be unused, duplicated, or overwrite a claim.
  - `vct` is `mandate.checkout.1` for a closed mandate and `mandate.checkout.open.1` for an open one.
  - `exp` and `iat` are checked with a 5-minute skew.
  - `checkout_hash` must equal the hash of `checkout_jwt`.
- **What the mandate must match.**
  - `checkout_jwt` is the attached form of a `merchant_authorization`. It must verify under a key this business still publishes.
  - Its terms must equal the checkout as it is now: everything the business signed except session state and offers the buyer did not choose (amended 7 December 2026, below; at first only id, currency, lines and totals). A price that moved after approval fails as `mandate_scope_mismatch`, and the answer carries the new terms, signed afresh.
- **Open-mandate constraints.**
  - `checkout.allowed_merchants`: a UCP checkout names no merchant, so the gateway matches an allowed merchant's `website` host, or an `id` that is a host name, against the storefront and gateway hosts.
  - `checkout.line_items` is checked as a maximum flow, so items shared between requirements are matched, not assigned greedily.
  - Any other constraint type fails, as AP2 requires.
- **Test vectors.** The SD-JWT digests are checked against RFC 9901's published examples, and JCS against RFC 8785's. Mandates are built in C# test helpers. Generating vectors with the AP2 Python SDK was not run in the build sandbox.

**The `/complete` pipeline.** The steps run in this order:
1. Expire the session and refresh any pending payment.
2. A completed checkout answers its order again, with no error, so a lost response can be read back.
3. Check AP2: the mandate is required, verified, compared with the current terms, and its constraints evaluated.
4. Re-validate the cart, or the order snapshot, through the assessor.
5. Select the instrument against the advertised handlers.
6. Apply the saved-card guard.
7. Take a 2-minute completion lease, so a second `/complete` gets `complete_in_progress`.
8. Place a pending order.
9. Pay, and map the result:
   - `paid` or `deferred` → `completed`, with `order {id, label, permalink_url}`.
   - `redirect` → `requires_escalation`, with `continue_url` set to the platform's payment page and a `requires_buyer_review` message.
   - Failure → `ready_for_complete`, with `payment_failed` (recoverable, `$.payment`). The order is kept, so the buyer can try another way to pay.

**After an order is placed.**
- The platform deletes the cart. From then on the session is rendered from a snapshot of the cart and its options, sealed with `PiiProtector` (`checkout_order_snapshots`). An order cannot be changed (`invalid_state`) and does not expire by the clock.
- The buyer returns from the payment page to `GET /payments/return/{id}`. The gateway re-reads the order (`order.get`), completes or cancels the session, and redirects to the order page. A `GET` on the checkout does the same re-read.
- Canceling while payment is pending also cancels the platform order.
- `permalink_url` is never empty. It is, in order of preference: the platform's order URL, else the storefront, else the gateway's return page, which then answers in place instead of redirecting to itself.

**Payment paths and handlers.**
- Each path is advertised only when it is switched on and the connector manifest supports it:
  - `com.ucpintegration.payment.hosted_page` (instrument `offsite`);
  - `com.ucpintegration.payment.cash_on_delivery`;
  - the admin's wallet handler (for example `com.google.pay`, instrument `card` with a token credential);
  - `com.ucpintegration.payment.saved_card`, whose config declares that it requires `dev.ucp.common.payment.ap2_mandate`.
- The vendor handler schemas are served under `ucpintegration.com/ucp/2026-08-25/schemas/payment/`.
- Settings are a singleton row (`payment_settings`). The defaults are hosted page and cash on delivery on, wallet and saved card off. `PUT /admin/payments` needs the new ManagePayments policy (Admin only), and is optimistic on `revision`.

**Saved-card guardrails (ADR-0006).**
- A saved card is accepted only with all of the following:
  - an autonomous AP2 mandate, meaning an open mandate closed by the agent; a closed mandate alone is refused;
  - a linked buyer (`ILinkedIdentityResolver`, Phase 7; until then nobody is linked, so `identity_required`);
  - a card the platform lists for that buyer;
  - the per-order limit, and the per-buyer limit over the last 24 hours;
  - the category allow-list.
- Turning saved cards on needs the liability terms accepted once. The time and the admin are recorded.
- The buyer is told of each charge (`ISavedCardNotifier`). Until notifications exist (Phase 6), this only logs.

## Consequences
- A UCP agent without AP2 can pay by hosted page, cash on delivery, or wallet token. AP2 agents get signed checkouts and mandate checks on top.
- The official suite's AP2 test serves its agent profile on `localhost`, which a gateway running in compose cannot reach. The `mandate_required` path is covered by the API's end-to-end tests instead (conformance/README.md).
- Raw card credentials and token binding are not offered. Card data never passes through the gateway.
- **Deferred:**
  - Order webhooks and polling, so a hosted-page payment completes without a return or GET (Phase 6).
  - Real identity linking (Phase 7).
  - Payment-path monitoring (Phase 10).

## Amendment (7 December 2026): checked against the AP2 reference SDK (security review M11)

Until now the mandate verifier had only seen mandates made by this repository's own test signer, which was written from the same reading of the specification as the verifier. It is now also run against checkout mandates made by the Python SDK of the AP2 reference repository (commit recorded in the vectors file): human-present, autonomous with either hop binding, with constraints, with `iat`/`exp`, and with the open mandate's selectively disclosable entries withheld. All verify, and the verifier reads from each the same claims the SDK's own verifier reads. `tests/Application.UnitTests/Ap2/Reference/README.md` says how to regenerate the vectors when AP2 changes.

One rule changed as a result. An open mandate must carry a `constraints` array, as the reference models require; before, a mandate that showed none was read as a mandate without limits. An empty array still means no limits. Entries the agent withholds allow nothing: an `allowed` list with no disclosed merchant refuses the business.

Known differences from the SDK that stay: it accepts chains of any depth (the gateway: one open mandate at most), and it also reads `delegate_payload` entries written as bare digest strings, which the gateway does not.

## Amendment (7 December 2026): the whole signed checkout is the terms (security review H3)

The comparison between the checkout a mandate approves and the checkout as it is now covered the id, currency, lines (id, item, quantity, totals) and totals. A mandate approved for one address therefore completed a checkout that had since been pointed at another address, another delivery option, another buyer or other discount codes, as long as the totals stayed the same.

`CheckoutTerms` now compares every member of the signed checkout except a fixed list that is not terms:

- `ucp`, `status`, `messages`, `expires_at`, `continue_url`, `order`: how the response was negotiated and where the session stands;
- `ap2`: the signature itself;
- in `fulfillment`, the destinations and options the buyer did not select, and `available_methods`: offers, which also differ between requests (a linked buyer's saved addresses are listed only on requests that carry the link).

So the buyer, the selected destination and option, the discounts, the legal links and every field of a line are terms. A member added to the checkout later is compared without a code change: the list says what to ignore, not what to check. Values are compared in canonical form (RFC 8785), and totals in any order.

Consequence: any change to the checkout after approval, including one that leaves the price alone, needs a new mandate. The refusal is `mandate_scope_mismatch`, says which part changed, and carries the checkout as it is now, signed, to approve.

## Amendment (7 December 2026): AP2 belongs to the checkout; a store can require it (security review M2)

Whether a mandate was needed was decided from the capabilities of the completing request alone. An agent that negotiated AP2 while building the checkout, and was given the business's signature for the buyer to approve, could complete without the approval by no longer listing AP2 in its profile.

- **Remembered on the checkout.** The first response of a checkout that negotiates AP2 sets `ap2_negotiated` on the session. From then on `/complete` without `ap2.checkout_mandate` is refused with `mandate_required`, whatever the completing request negotiates. A mandate that is sent is always verified, negotiated or not.
- **A store rule per payment path.** Payment settings carry, for the hosted page, cash on delivery and the wallet, "only with the buyer's signed approval". An order paid by such a path completes only with a mandate, also for an agent that never negotiates AP2; it is refused with `mandate_required` and can pay another way. The saved card always needed one. The rule is off by default, because it shuts out agents without AP2.
- **Advertised.** A path under the rule says so in its handler declaration (`config.requires`), as the saved card does. The wallet's `config` belongs to the wallet's own schema and is left alone; there the refusal says it.

Not covered: an agent that never negotiates AP2 on a path without the rule completes without a mandate, as before. That is the protocol's design (AP2 is an optional extension); the store rule is the control for a store that wants more.

## Amendment (7 December 2026): delegated hops as the draft defines them (security review M14)

The verifier accepted delegated mandates that the Delegate SD-JWT draft AP2 v0.2 cites does not allow, so the gateway and a payment service that follows the draft could disagree on whether a purchase was authorized.

- **`aud` and `nonce` are required** on every delegated hop (a KB-SD-JWT is a Key Binding JWT: draft §5.1.4, RFC 9901 §4.3), and on the Key Binding JWT of a single-token mandate.
- **`aud` must name this business** on the closing hop: the host of the storefront URL or of the gateway's public URL, as a URL or a bare host. Neither AP2 nor UCP says what `aud` is, so this is our decision: the reading that keeps a mandate made out to one merchant from being used at another. A mandate made out to anything else is refused with `mandate_scope_mismatch`.
- **`nonce` must be present; its value is not checked.** UCP has no challenge to compare it with. Replay stays bounded by the checkout JWT, which names one checkout session that completes once.
- **A hop's `cnf` is read from its delegate payload only** (draft §6 step 3.1). A `cnf` beside `delegate_payload` is ignored.
- **No Key Binding JWT after a delegated hop.** The draft allows it only after a `kb-sd-jwt+kb` final hop; the AP2 reference SDK neither writes nor accepts that form, and neither does the gateway. A mandate that is a single SD-JWT may still carry one.

Consequence for agents: a platform whose closing hop carries another `aud` (for example a merchant id that is not a host name) is refused until it names the storefront or the gateway. The refusal says so.

## Amendment (7 December 2026): what a saved-card charge rests on (security review M1)

### Trust model

A saved card is charged with no buyer present. The gateway cannot ask the buyer, so the charge rests on exactly these, and a store that turns the path on accepts them:

1. **The agent platform.** The root of every mandate is signed with a key from the platform's profile. The gateway has no credential of the buyer's own (mandates from a user credential, `x5c`, are not accepted), so that the buyer approved the open mandate is the platform's word. A dishonest or compromised platform can mint mandates.
2. **The identity link.** That the buyer of this checkout is the store customer who owns the card rests on the link: a code sent to the phone on the store account plus, for a first link, a code emailed to the account (ADR-0015, H1, H2, M5).
3. **The store's own limits.** Most for one order, most for one buyer in a day, optional category list. These hold whatever the mandate says.
4. **Being told.** The buyer gets a text after every charge, and the store is merchant of record and handles disputes (liability terms accepted by an Admin).

The mandate itself is what turns "the platform says so" into something specific enough to dispute. So for this path it must be specific.

### Rules added

For a saved card (`SavedCardMandate`), on top of every other check:

- The open mandate and the closed mandate must each carry `exp`. The open mandate may reach at most 31 days ahead, the closed one at most 24 hours. Measured from now, not from `iat`.
- The open mandate must carry both a `checkout.allowed_merchants` and a `checkout.line_items` constraint. Both are then evaluated as before: this business must be among the merchants, and the checkout's items must be the ones allowed. AP2 puts amount limits on the payment mandate, which a UCP business never sees; the store's own limits (point 3) stand in for them.

For every path (`CheckoutMandateVerifier`):

- A single-token mandate that confirms a holder key (`cnf`) must carry the Key Binding JWT that proves its holder presents it. Before, the proof was verified when sent and not missed when absent.

These are stricter than AP2 requires. A mandate that fails them is still a valid AP2 mandate and pays the other ways; only the saved card refuses it, with `mandate_scope_mismatch` and what is missing. The lifetimes are constants, not settings.

## Amendment (7 December 2026): no AP2 Checkout Receipt is returned (security review L9)

AP2 v0.2 says the merchant returns a signed Checkout Receipt once it accepts or rejects a checkout mandate: a JWT with `status`, `iss`, `iat` and `reference` (the hash of the closed mandate), with `order_id` on success and `error` on failure. The gateway returns the completed checkout on success and a `mandate_*` error code on failure, and builds no receipt.

**Decision: the gateway does not return a receipt, for now.**

- The UCP 2026-08-25 AP2 extension is the binding the gateway implements, and it defines error codes only. It has no field for a receipt, in the complete response or anywhere else. A receipt put in a field of our own would be read by no agent that follows UCP, and could collide with whatever UCP defines later.
- What the receipt is for is mostly covered already. The complete response is signed with the business key and names its request (ADR-0012), so the agent holds a signed record of the outcome and of the order. The checkout it signed carried the merchant authorization over the same terms. What is missing is the receipt's own shape: one JWT whose `reference` ties the outcome to the mandate's hash.
- The cost of not having it: an AP2 agent that insists on a receipt, as the specification allows it to, cannot complete a mandate-backed checkout here. None of the agents the gateway has been run against does.

**Revisit when** UCP defines where a receipt goes, or an agent platform a store needs asks for one. The likely shape then is a JWT signed with the business key in the `ap2` object of the complete response, and of the error for a rejected mandate.

The gap has not been raised with UCP. That is the store owner's call to make.
