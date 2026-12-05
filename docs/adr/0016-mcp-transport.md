# ADR-0016: The MCP binding of the shopping service
Status: Accepted (Phase 8). Builds on ADR-0007, ADR-0011, ADR-0012 and ADR-0015.

## Context
UCP `2026-08-25` binds the shopping service to MCP as well as REST (`services/shopping/mcp.openrpc.json`, `transports/mcp_tool_call.json`). Each OpenRPC method becomes an MCP tool: `params.name` is the operation, `params.arguments` holds `meta` (`ucp-agent.profile`, `idempotency-key`), `id` for an addressed resource, and the domain payload (`checkout`, `cart`, `catalog`). The business must answer over Streamable HTTP, put the UCP payload in `result.structuredContent` (and SHOULD repeat it as text in `content[]`), return business outcomes as results with `messages`, and return protocol errors as JSON-RPC errors with the HTTP status REST would use (overview, Error Codes). Signing is the same as REST: the JSON-RPC message is the HTTP body, bound by `Content-Digest`. PLAN Phase 8 asks for the same Application handlers behind both transports, with one auth, rate-limit and audit path.

## Decision
**One pipeline, two transports.** `UcpPipeline.ProcessAsync` takes a transport-neutral `UcpCall`: the HTTP request as received (for RFC 9421 verification and the digest), the `UCP-Agent` value, the bearer token, the idempotency key and its operation scope, and the operation's JSON payload. Negotiation, agent admission (signature or API key, registry status, rate limit), identity linking, the capability check, idempotency and handler execution all live there. REST builds the call from headers and the body; MCP from the tool arguments. Neither transport has its own checks.

**Endpoint.** `POST /ucp/mcp`, declared in `/.well-known/ucp` as a second `dev.ucp.shopping` entry (`transport: mcp`, schema `services/shopping/mcp.openrpc.json`). Stateless Streamable HTTP: one JSON-RPC message per POST, one `application/json` answer, no `Mcp-Session-Id` and no server-sent stream, so `GET` and `DELETE` answer 405. JSON-RPC batches are refused (`-32600`); MCP dropped them in 2025-06-18. Notifications and client responses get 202.

**Lifecycle.** `initialize` echoes the client's protocol version when it is one of `2025-11-25`, `2025-06-18`, `2025-03-26`, else offers `2025-11-25`; an unsupported `MCP-Protocol-Version` header is a 400. `initialize`, `ping` and `tools/list` need no agent: like the profile, they reveal only what the store offers. `tools/list` lists the tools of the capabilities the published connector supports, so nothing is offered that it cannot do. Tools declare an input schema (meta, id, payload, with `idempotency-key` required on `complete_checkout`, `cancel_checkout` and `cancel_cart`), an object `outputSchema` naming the UCP schema, and hints: reads are read-only; updates (full replacements) and cancels are destructive; reads, updates and cancels are idempotent, creates and `complete_checkout` are not (a repeat without the same key makes another resource or attempt).

**The agent.** `meta["ucp-agent"].profile` (and `version`, if sent) becomes the `UCP-Agent` value. A `UCP-Agent` header may be sent too, for example to sign it; when both are present they must name the same profile. Without either, negotiation answers `invalid_profile_url`. The idempotency key comes from `meta["idempotency-key"]` or the header, which must agree. The bearer token of a linked buyer rides on the HTTP `Authorization` header, as on REST.

**Idempotency.** The key is scoped to agent, buyer, `mcp`, tool name and resource id, and fingerprinted on the payload argument alone, so a retry with a fresh JSON-RPC `id` replays. The stored answer is the UCP payload; a replay wraps it under the retry's `id`. REST and MCP keys never collide.

**Results and errors.**
- A resource or business outcome (including `capabilities_incompatible` and `messages`-only answers such as `not_found` on a cart) is a `result` with `structuredContent`, the same JSON as text in `content[0]`, and `isError: false`. HTTP 200, even where REST says 201.
- A protocol refusal is a JSON-RPC `error` with `data: {code, content}` (plus `continue_url` and `retry_after` when known), the REST HTTP status, and its `Retry-After` and `WWW-Authenticate` headers. Codes follow the overview: `-32001` for `invalid_profile_url`, `profile_unreachable`, `profile_malformed`, `version_unsupported`; `-32600` for any other 400 (`digest_mismatch`, `algorithm_unsupported`, `invalid_request`, `request_too_large`); `-32603` for a 500; `-32000` for the rest (401, 403, 409, 429, 503). A refused bearer token is 401 with the Bearer challenge and `data.code: identity_required`.
- Malformed tool arguments (unknown tool, missing `id` or payload, a missing required idempotency key) are `-32602` with HTTP 200; unknown methods `-32601`; unparseable JSON `-32700` with 400.
- Answers are signed with the business key exactly as REST answers are; the signature covers the JSON-RPC body.

**Origin.** Agents call from servers and send no `Origin`. A request that has one is accepted only from the gateway's own origin (MCP's DNS-rebinding guidance); others get 403.

## Consequences
- Every check added to the pipeline applies to both transports at once; the E2E suite drives the same flows over both.
- The official conformance suite marks every MCP requirement untestable, so the MCP binding is covered by our own tests until it grows an MCP runner.
- `outputSchema` describes an object rather than `$ref`-ing the UCP schema: the same tool returns either the resource or an `error_response`, and MCP clients validate `structuredContent` against it.
- Stateful sessions and server-to-client streams can be added later behind the same endpoint if a UCP version asks for them.
