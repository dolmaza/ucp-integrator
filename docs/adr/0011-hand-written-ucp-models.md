# ADR-0011: Hand-written UCP wire models, checked against the vendored schemas
Status: Accepted (Phase 3)

## Context
PLAN Phase 3 item 1 called for C# models generated at build time from the official UCP JSON Schemas. The `2026-08-25` schemas lean on `allOf` composition, `$ref` across files, open `additionalProperties`, and extension points that each capability fills in differently: a checkout grows `fulfillment`, `discounts` or `buyer.personal_id` only when those capabilities are negotiated. A generated type flattens that composition, so it cannot tell the code which fields belong to which capability, and that is exactly what negotiation needs to know.

## Decision
- The wire models in `Application/Ucp/Models` are written by hand: one record per schema object the gateway produces or reads, with nulls omitted and snake_case naming (`UcpJson.Options`).
- The official schemas are vendored, unmodified, under `backend/ucp-integrator-api/contracts/ucp/2026-08-25/` (tag `v2026-08-25`). The vendor extensions `com.ucpintegration.shopping.buyer_identity` and `address_details` are under `contracts/ucpintegration/`.
- Conformance is enforced in tests instead of by construction: the responses in `Api.EndToEndTests/Ucp` are validated against the vendored schemas (JsonSchema.Net), and CI runs the official conformance suite.

## Consequences
The models read like the spec and carry only what the gateway uses. A field the gateway forgets is not a compile error: the schema tests and the conformance suite catch it. Moving to a new UCP version means vendoring its schemas, updating the models, and fixing what the tests report.
