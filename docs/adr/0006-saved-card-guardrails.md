# ADR-0006: Guardrails for saved-card, human-not-present payments
Status: Accepted (Q31, Q33)

## Decision
- Off by default; an Admin enables it and accepts the liability terms.
- Requires a linked identity. The card is a **platform** payment token; the integrator stores only `LinkedIdentity ↔ platformTokenId`.
- A card can only be saved during a payment where the shopper is present, with explicit consent.
- Charges require valid AP2 open-mandate constraints **and** the merchant's own limits (per order, per day per shopper, allowed categories).
- The shopper gets an SMS after every charge, and every charge is audited.

## Amendment (7 December 2026): the daily limit is the customer's (security review M3)

"Per day per shopper" was counted per identity link. A link belongs to one agent's OAuth client and ends when it is revoked, so one store customer could have several over a day: by linking again after an unlink, or by linking through a second agent. Each link started with a full allowance.

The limit is now counted per store customer. A checkout that charges a saved card records the platform's customer reference (`checkout_sessions.charged_customer_ref`), and the day's total is summed over that reference, whichever link or agent each charge came through. The migration gives saved-card charges made before it the customer of the link they were charged through, so the day of the upgrade is counted in full.

What it does not cover: one person with two store accounts is two customers. The gateway cannot tell; the store's own account rules apply.

