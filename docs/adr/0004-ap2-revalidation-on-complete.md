# ADR-0004: AP2 mandate verification and cart re-validation on /complete
Status: Accepted (Q14, Q28)

## Decision
The integrator implements:
- `merchant_authorization`: a detached ES256 JWS over the JCS-canonicalized checkout
- an AP2 v0.2 verifier: SD-JWT plus key binding, `vct`, `exp`, and open-mandate constraints

On `/complete` it re-reads the platform cart and compares it with the checkout embedded in the mandate. Any difference returns `mandate_scope_mismatch` together with a freshly signed checkout. Nothing is charged unless they match.

## Consequences
The shopper's approval always covers the real current price. The integrator needs its own crypto library, since there is no .NET SDK, tested against the vectors from the AP2 samples.
