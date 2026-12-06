# Threat model — UCP Integrator

PLAN Phase 11.2, written against the code at the end of Phase 11 and the VPS deployment
([`deploy/vps/`](../../deploy/vps/), [runbook](../runbooks/deploy-vps.md)). Decisions it relies on: ADR-0004
(AP2 re-validation), ADR-0005/0006 (payment by the platform, saved-card guardrails), ADR-0007/0012 (security model,
agent authentication, PII), ADR-0015 (OAuth server), ADR-0016 (MCP), ADR-0018 (audit), ADR-0019 (deployment).
Review it whenever a trust boundary moves: a new transport, a new outbound call, a new secret.

## 1. What we protect

| Asset | Why it matters | Where it lives |
|---|---|---|
| Money movement | a forged or replayed completion places and pays orders | `/complete`, platform payment |
| Saved-card charges (path d) | human-not-present charges on a shopper's card | AP2 open mandate + merchant limits |
| Platform credentials | full access to the merchant's store API | vault (AES-GCM, master key) |
| Signing keys | `merchant_authorization`, webhook and profile signatures: impersonating the merchant | vault, published in the profile |
| Shopper personal data | phone, address, personal ID, passport number | field-encrypted columns, masked audit payloads |
| Admin console | changes connectors, payments, keys, agent approvals | `/admin/*` behind JWT + roles |
| Vault master key | decrypts all of the above | `secrets/vault-master-key` on the server only |
| Availability | agents give up on a slow or failing store | the single VPS |

## 2. Actors

| Actor | Trust |
|---|---|
| Approved AI agent platform | authenticated by RFC 9421 signature (keys from its profile) or an API key; rate-limited per agent |
| Unknown or hostile agent | can reach every public endpoint; enrolls as `PendingApproval` by default and is refused until approved |
| Shopper | reaches only the hosted OAuth sign-in/consent pages and the platform's payment page |
| E-commerce platform | trusted source of truth; its webhooks are HMAC-verified |
| Merchant staff | Admin / Integrator / Viewer roles |
| Server operator | root on the VPS: fully trusted (holds the master key) |

## 3. Trust boundaries and data flows

```
 internet ─┬─► Caddy (TLS) ─► agent host:  /.well-known/ucp, /ucp/v1/*, /ucp/mcp, /oauth/*, sign-in pages,
           │                               /platform/webhooks/*            (no /admin: 404)
           └─► Caddy (TLS) ─► admin host:  UI, /admin/*, /health           (optional IP allow-list)
                               │
                      api ─────┼──── outbound (SSRF-guarded): agent profiles, platform API, SMS (Brevo)
                      worker ──┘                              order webhooks to agents, platform polling
                               │
                 internal network: Postgres · Redis · RabbitMQ (no host ports, no internet)
```

B1 internet → Caddy · B2 Caddy → api/ui · B3 api/worker → outbound internet · B4 app → data stores ·
B5 server → GitHub/GHCR (deploys).

## 4. Threats and controls (STRIDE)

### Agent-facing UCP (REST and MCP)

| # | Threat | Controls | Evidence |
|---|---|---|---|
| A1 | **Spoofing** an approved agent | RFC 9421 signature over method, target, `content-digest`, `ucp-agent`; keys only from the agent's own profile; `created`/`expires` window; API key bound to the profile URL; admission refuses `PendingApproval`/`Denied` | `AgentAuthenticator`, `RequestSignatureVerifier`, `AgentSecurityTests` |
| A2 | Body **tampering** in transit | TLS; `Content-Digest` checked in constant time and covered by the signature | `ContentDigest` |
| A3 | **Replay** of a signed request | every state-changing request must carry a signed `Idempotency-Key`, whose first answer is replayed for 48 hours (Redis), so a captured request repeats nothing; a signature that carries `created` is refused once older than `SignatureMaxAge` (`created` itself is optional, as in UCP); the checkout state machine refuses a second completion | `RequestSignatureVerifier`, `IIdempotencyStore`, `CheckoutTests` |
| A4 | Completing with a **price or cart the shopper never approved** | AP2 mandate verification (SD-JWT + key binding, `vct`, `exp`, our `merchant_authorization` by `kid`), then the platform cart is re-read and compared; mismatch → `mandate_scope_mismatch` | ADR-0004, `PaymentTests` (price drift) |
| A5 | Saved-card **abuse** | off by default; Admin opt-in with liability acceptance; linked identity required; per-order and per-day limits and category allow-list on top of mandate constraints; SMS after every charge | ADR-0006, `SavedCardGuard` |
| A6 | Reading **another agent's** checkout or order | sessions are scoped to the agent that created them (`not_found` otherwise) | `Checkout_OfAnotherAgent_IsNotFound` |
| A7 | **DoS** by one agent | per-agent token bucket (Redis); body cap 1 MiB on UCP, 4 MiB overall | `RedisAgentRateLimiter`, `UcpPipeline` |
| A7a | **DoS, reflection and enrolment flooding** through the unauthenticated `UCP-Agent` header (each call fetches the named profile before any signature is checked) | per-IP limit on `/ucp/*` and `/ucp/mcp` (IPv6 counted per /64) ahead of negotiation; bad answers remembered for 60 s per URL, and an origin that could not be reached 3 times within 60 s left alone until it lapses; at most 4 fetches in flight per origin; at most 5 self-enrolled agents per origin, the rest need an admin to register them | `PlatformProfileFetcherTests`, `AgentSecurityTests`, `ClientNetworkTests` |
| A8 | **SSRF** through the agent profile URL | https only (http only when `AllowInsecureProfileUrls`, a dev setting); private, loopback and link-local addresses refused at connect time (DNS rebinding included); no redirects; size and time limits | `NetworkGuard`, `PlatformProfileFetcherTests` |
| A9 | **DNS rebinding / cross-site** calls to MCP | `Origin` must match the gateway's own origin | `McpServer` |
| A10 | Profile and links **poisoned through the Host header** | `Ucp:PublicBaseUrl` is required (https origin) outside Development and used for the profile, OAuth issuer and order links; production also filters `AllowedHosts` | `PublicBaseUrlValidationTests` (Phase 11) |
| A11 | Client **IP/scheme spoofing** via `X-Forwarded-*` | forwarded headers honoured only from Caddy's fixed address | `ReverseProxyTests` (Phase 11) |

### Shopper identity linking (OAuth server, SMS sign-in)

| # | Threat | Controls |
|---|---|---|
| S1 | Authorization-code interception | PKCE S256 required; exact `redirect_uri` match at authorize and token; codes single-use |
| S2 | Login CSRF / session fixation on hosted pages | the authorization request is bound to the browser (`IsBoundTo`), consent is explicit |
| S3 | OTP brute force / SMS pumping | OTP hashed and compared in constant time; the sign-in fails after the maximum wrong codes; per-phone send throttle; per-IP rate limit on OAuth and sign-in endpoints |
| S4 | Refresh-token theft | rotation with reuse detection: reusing a rotated token revokes the link (`IdentityLinkingTests`) |

### Platform side

| # | Threat | Controls |
|---|---|---|
| P1 | Forged order webhooks | HMAC-SHA256 with a vault-held shared secret, constant-time comparison; endpoint off unless enabled; the orders named are read back from the platform, never trusted from the body |
| P2 | Mapping mistakes or a malicious template exfiltrating data | Scriban sandbox (no I/O, imports, time and loop budgets, regex timeouts); outbound calls only to the connector's configured base URLs; draft → tested → published with rollback |
| P3 | Credential leakage in traces | auth material redacted from test-run traces (`OperationExecutorTests`); credentials write-only in the console |

### Admin console

| # | Threat | Controls |
|---|---|---|
| C1 | Credential stuffing / brute force | lockout after 5 failures for 15 minutes; per-IP rate limit on `/admin/auth/*`; bootstrap Admin must change its password |
| C2 | Session theft | access token 15 min in memory only; refresh token HttpOnly, Secure, path `/admin/auth`, rotated with reuse detection |
| C3 | Privilege escalation | secure-by-default fallback policy; role policies per area (security, payments, linking and reveal are Admin-only) |
| C3a | An **Integrator reading secrets** by pointing a connector draft at their own server | each secret is bound to the hosts it may be sent to, and only an Admin sets them; the engine neither sends nor signs with a secret for any other host; the gateway's own secrets have no host | `SecretBindingTests`, `OperationExecutorTests`, ADR-0007 |
| C4 | XSS in the console | React escaping; strict CSP from Caddy (`script-src 'self'`, `connect-src 'self'`, `frame-ancestors 'none'`); no third-party scripts or fonts |
| C5 | Admin surface exposed to the internet | admin API answers only on the admin host; optional `ADMIN_ALLOWED_IPS` allow-list (everything but `/health`, which the agent host serves anyway) |
| C6 | Insider reading personal data | masked everywhere by default; reveal is Admin-only and audited **before** the payload is decrypted (ADR-0018) |

### Data at rest and operations

| # | Threat | Controls |
|---|---|---|
| D1 | Database or backup theft | credentials, signing keys and PII encrypted with keys derived from the master key, which is never in the database or its backups; backups `0600` in a `0700` directory |
| D2 | Secrets in environment, logs or images | Docker secrets as files (`/run/secrets`); images contain no secrets; gitleaks in CI; audit payloads masked; Serilog structured fields only |
| D3 | Data kept forever | retention purge (default 90 days) in the Worker |
| D4 | Vulnerable dependencies or base images | Trivy on every image in CI and at release (fixable HIGH/CRITICAL fail); NuGet and runtime npm audits in CI; SBOM per image on each release |
| D5 | Supply chain in CI | third-party actions in the release, deploy and rollback workflows pinned to commit SHAs; least-privilege `permissions:`; `packages: write` only in the release image job |
| D6 | Unreviewed production change | deploys only from release tags; `production` environment with required reviewers; the server's host key pinned (`DEPLOY_KNOWN_HOSTS`) |

## 5. Phase 11 review: findings

| ID | Finding | Severity | Status |
|---|---|---|---|
| SR-1 | Behind a TLS proxy the api saw `http` and the proxy's address: profile URLs advertised `http`, RFC 9421 `@scheme`/`@target-uri` could not match what agents signed, and per-IP rate limits (admin login, OAuth) shared one bucket | High | Fixed: `ReverseProxy` settings, known proxies only |
| SR-2 | `Ucp:PublicBaseUrl` was documented as required but not enforced; unset, the profile and OAuth issuer followed the Host header and order links pointed at `localhost` | Medium | Fixed: validated on start outside Development; `AllowedHosts` in production |
| SR-3 | Request bodies up to Kestrel's 30 MB default on the admin API and webhooks | Low | Fixed: 4 MiB |
| SR-4 | Postgres refused connections under bursts (two pools per process, up to 400 connections against 100): requests failed with 500 instead of queuing | Medium (availability) | Fixed: one pool per process, bounded (performance baseline) |
| SR-5 | The admin UI image's base (`nginx:1.27-alpine`) had 80 fixable HIGH/CRITICAL CVEs | Medium | Fixed: `nginx:1.30-alpine` + `apk upgrade`; Trivy now gates CI and releases |
| SR-6 | The UI image's health check called `localhost`, which resolves to `::1` where nginx does not listen: the container never became healthy | Low | Fixed |
| SR-7 | `orval` (development-only code generator) has critical advisories fixed only in a major version that renames every generated export | Low (never shipped; reads only our own OpenAPI document) | Accepted for now; follow-up to upgrade |
| SR-8 | The admin host's `ADMIN_ALLOWED_IPS` rule never applied: Caddy orders `handle` before `respond`, so every request was proxied before the 403 | Medium | Fixed: the rules sit in a `route` block (verified with a restricted and an open list); `/health` is exempt so the deploy probe passes from the server |

## 6. Residual risks (accepted, with the reason)

| Risk | Why accepted | Revisit when |
|---|---|---|
| A signed request can be replayed inside its validity window | no nonce store; writes are idempotent and the checkout state machine refuses repeats, so a replay re-reads or no-ops | an operation becomes non-idempotent |
| Profile fetches for **unknown** agents are not rate-limited per client IP (an attacker can make the gateway fetch many URLs) | fetches are SSRF-guarded, small and time-bounded; agent platforms often share egress IPs, so a per-IP limit risks throttling real agents | abuse is seen in the audit log; add a per-IP limiter on enrollment |
| The vault master key cannot be rotated in place | rotation needs re-encryption of every sealed value; no tool yet | before a second deployment shares an operator, or on suspected exposure |
| One server: no redundancy | single-tenant v1 scope (ADR-0010); nightly off-site backups and a tested restore bound the loss to a day | a store needs an availability SLO |
| The admin console is reachable from the internet unless `ADMIN_ALLOWED_IPS` is set | merchants without fixed IPs; lockout, rate limits and short-lived tokens apply | always set the allow-list where the merchant has stable addresses |
| No WAF / bot protection in front of Caddy | traffic is machine-to-machine by design; per-agent limits and signatures do the gating | volumetric attacks: put a CDN/WAF in front (then extend `ReverseProxy:KnownNetworks`) |
| `Unsigned requests` can be allowed by policy | needed for early partners and the conformance suite; on by default (signatures required) and only an Admin can change it | AP2 agents all sign |
