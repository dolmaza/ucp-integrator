# ADR-0005: The platform performs payment; order placed pending first
Status: Accepted (Q5, Q23, Q29, Q30, Q33)

## Decision
The integrator never charges anything and never sees card data. After verifying the AP2 mandate, it creates a **pending** order on the platform and calls the platform's pay operation. The platform's answer is mapped to a UCP status:
- `Paid` → `completed`
- `Redirect(url)` → `requires_escalation` with a `continue_url`
- `Failed` → error

Pending orders are cancelled after a timeout.

Payment paths:
- (a) hosted page
- (b) wallet token
- (c) cash on delivery
- (d) saved card, human not present

Each path is **advertised only if the connector manifest declares support** for it.

## Consequences
The integrator stays outside PCI scope and uses the merchant's existing payment plugins. Paths (b) and (d) depend on what the platform's payment plugins can do. Direct PSP adapters (BOG/TBC) are deferred.
