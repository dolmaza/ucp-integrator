# ADR-0001: Hybrid connector model behind a canonical contract
Status: Accepted (2026-12-04, grilling Q1, Q16)

## Context
The integrator must work with any e-commerce platform (req. 2, 7) and let mappings be configured from a UI (req. 6).

## Decision
Define a canonical contract of ports (catalog, cart, fulfillment, order, payment, customer, order events). The default implementation is a **declarative HTTP connector** configured in the UI: **JSONPath** for response mapping and **Scriban** for request templates and transforms, run in a sandbox. Individual operations can be replaced by **C# code adapters** when declarative mapping can't express them.

## Consequences
No code is needed per platform in the common case. The hard flows still have an escape hatch. The mapping engine must be sandboxed (no IO, limited loops and time) and restricted to an outbound allow-list (SSRF).
