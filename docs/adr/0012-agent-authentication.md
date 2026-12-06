# ADR-0012: Agent authentication, signing keys and PII at rest
Status: Accepted (Phase 4). Refines ADR-0007.

## Context
ADR-0007 chose RFC 9421 signatures, an agent registry with approval and per-agent rate limits, optional API keys, ES256 signing keys in `IKeyVault`, and field-level PII encryption with retention. Phase 4 builds them. The UCP `2026-08-25` signatures note and the overview leave several choices open: where an agent's keys come from, which components a signature must cover, what an API key looks like, how the gateway signs its own answers, and what happens to an agent nobody has seen before.

## Decision
**The gate.** Every UCP request passes `AgentAuthenticator` after negotiation, in this order: Content-Digest check, signature verification, API key, policy, registry, rate limit.
- **Keys come from `UCP-Agent` only.** The verifier resolves `keyid` in the `keys[]` of the profile the `UCP-Agent` header names. Web Bot Auth requests (`tag="web-bot-auth"`) are accepted with the same resolution, plus WBA's own rules: `created` and `expires` are required, `kid` must be the key's RFC 7638 thumbprint, and the request must send `Signature-Agent` and cover it as `"signature-agent";key=` the signature's label; the whole header does not count. `Signature-Agent` is never fetched; it would let a request choose where its own keys come from.
- **Coverage gate.** A signature must cover `@method`, `@authority`, `@path`, `@query` when there is one, and `content-digest` and `content-type` when there is a body. It must also cover `ucp-agent` and `idempotency-key` whenever they are sent. Freshness: a signature that carries `created` must be no older than 5 minutes (`Ucp:SignatureMaxAge`), with 1 minute of clock skew. Up to 5 signatures are tried; one good one admits.
- **Replay protection is the `Idempotency-Key`** (amended after the security review, findings M4 and M13, GitHub issue #10). The first version of this ADR required `created` on every signature and left the key optional. UCP does the opposite (`signatures.md`, Replay Protection): `created` is optional on UCP's own signatures, and the signed `Idempotency-Key`, which `rest.openapi.json` requires on create, update, complete and cancel, is what keeps a captured request from repeating. The gateway now follows UCP on both counts. A default UCP signature without `created` is accepted, and when `created` or `expires` is sent it is still enforced. Every state-changing request, REST or MCP, must carry an `Idempotency-Key` (`invalid_request`, 400, checked before the profile is fetched); the stored answer is replayed for 48 hours. The two changes ship together: accepting undated signatures while the key stayed optional would have left such a request replayable for ever. Reads carry no key, so an undated signed read can be repeated; UCP accepts that, and it changes nothing. Web Bot Auth signatures still need both `created` and `expires`.
- **Algorithms:** ES256 and ES384 (raw r‖s, not DER), and Ed25519. Ed25519 uses BouncyCastle because .NET has no Ed25519 API. An unknown `kid` forces one profile refresh, which is throttled per origin (`Ucp:ProfileCacheMinTtl`, 60 s), so a key the agent has just rotated in is picked up.
- **API keys** go in `X-API-Key` as `ucpk_{12-char prefix}_{43-char secret}`, and only a SHA-256 hash is stored. A key is bound to its agent: it is refused unless `UCP-Agent` names that agent's profile (`api_key_invalid`). An agent has at most 5 active keys. The secret is returned once, with `Cache-Control: no-store`.
- **Policy** is a singleton row. Its defaults are secure: signed requests required, new agents held for approval, 120 requests a minute, 90 days' retention. A first-time agent is enrolled with the policy's `newAgentStatus`. Pending and denied agents get `profile_not_trusted` (403). Admins can open the gate to unsigned agents (`requireSignedRequests=false`). The conformance stack and the shopping E2E fixture do that, because the official suite does not sign.
- **Rate limit:** a Redis token bucket per agent: a Lua script on Redis `TIME`, with a refill equal to the minute limit. It fails **open** when Redis is down, unlike idempotency, which fails closed: an outage must not take shopping down. A throttled request gets 429 `rate_limited` with `Retry-After`.
- **Error codes** (UCP error bodies): `digest_mismatch` and `algorithm_unsupported` give 400; `signature_missing`, `signature_invalid`, `key_not_found` and `api_key_invalid` give 401 with `WWW-Authenticate: Signature`; `profile_not_trusted` gives 403; `rate_limited` gives 429.

**Business signing keys.**
- One active ES256 key at a time, enforced by a filtered unique index. Its public half is in `/.well-known/ucp` `keys[]`. A rotated key retires and stays published for a grace period (`SigningKeys:RetiredKeyGrace`, 7 days). An admin can revoke a retired key early; the active key cannot be revoked.
- Every UCP response is signed with RFC 9421 over `("@status" "content-digest" "content-type")`, with `created` and `keyid`, and carries `Content-Digest`. A signing failure is logged and the response goes out unsigned rather than failing the request.
- Private keys live in the vault under the reserved `system:` namespace. The connector-facing `IKeyVault` cannot read, list or write that namespace, so a connector's `auth.secretRef` can never reach a signing key.
- A hosted bootstrapper creates the first key at startup.

**PII at rest.**
- `PiiProtector` seals fields with AES-256-GCM. The key is HKDF-derived from the vault master key, and the field's purpose is bound as associated data. Connector test-run results are sealed, since they hold raw platform payloads.
- The migration deletes existing test runs. The product is pre-release, so nothing is lost.
- **Retention purge:** a background service, hourly, deletes connector test runs, and checkout and cart sessions that ended (completed, canceled or expired) longer ago than the policy's retention. It runs in the API until the Worker exists (Phase 6). *Amended by ADR-0014: it now runs in the Worker and also purges orders, finished webhook deliveries and published outbox rows.*

**Before the agent is known** (added after the security review, finding H4). The `UCP-Agent` header is unauthenticated, and negotiation fetches the profile it names before any signature is checked. Four bounds apply to that step:
- A per-IP limit on `/ucp/*` and `/ucp/mcp` (`RateLimiting:Auth:UcpPermitLimit`, 600 a minute; an IPv6 /64 counts as one client), ahead of negotiation. Its 429 is a UCP `rate_limited` error written unsigned, so a flood cannot make the gateway sign.
- A failed profile fetch is remembered for `Ucp:ProfileFailureCacheTtl` (60 s). A bad answer (an error status, a document that is not a profile) is remembered per URL, and the origin's other profiles stay fetchable, so a caller cannot lock out a platform by naming a missing path on its origin. An origin that could not be reached `Ucp:ProfileOriginFailureThreshold` (3) times within that time is not contacted again until it lapses; one slow answer alone shuts nobody out.
- At most `Ucp:MaxConcurrentProfileFetchesPerOrigin` (4) fetches run against one origin; one more is refused at once, not queued.
- An origin enrols at most `Ucp:MaxDiscoveredAgentsPerOrigin` (5) agents by calling, whatever their status. An agent is its exact profile URL, so without the cap one origin could fill the approval queue, or multiply its rate limit when new agents are allowed, by varying the URL. Past the cap the caller gets `profile_not_trusted`, and an admin registers the agent.

**Admin.**
- `/admin/agents/*` writes need ManageIntegration (Admin, Integrator).
- `/admin/security-policy` and `/admin/signing-keys` writes need the new ManageSecurity policy (Admin only).
- Viewers read everything.

## Consequences
- A spec-compliant agent that signs works with no setup beyond approval. A platform that cannot sign gets an API key, and that key still names one agent.
- The conformance suite runs under a permissive policy, so it does not exercise the signature path. The E2E suite `AgentSecurityTests` does: it signs real requests and checks response signatures against the published profile.
- **Deferred:**
  - Masking PII in logs. Nothing logs PII yet; this arrives with the audit log (Phase 10).
  - Revealing masked PII in the UI. There is no buyer PII view yet.
  - Sealing checkout buyer fields. They are needed in clear for the `/complete` pipeline, which is redesigned in Phase 5.
  - KMS adapters for the vault.
