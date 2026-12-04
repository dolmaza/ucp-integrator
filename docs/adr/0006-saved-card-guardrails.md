# ADR-0006: Guardrails for saved-card, human-not-present payments
Status: Accepted (Q31, Q33)

## Decision
- Off by default; an Admin enables it and accepts the liability terms.
- Requires a linked identity. The card is a **platform** payment token; the integrator stores only `LinkedIdentity ↔ platformTokenId`.
- A card can only be saved during a payment where the shopper is present, with explicit consent.
- Charges require valid AP2 open-mandate constraints **and** the merchant's own limits (per order, per day per shopper, allowed categories).
- The shopper gets an SMS after every charge, and every charge is audited.
