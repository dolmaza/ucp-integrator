# Threat model — UCP Integrator

PLAN Phase 11.2, written against the code at the end of Phase 11 and the VPS deployment
([`deploy/vps/`](../../deploy/vps/), [runbook](../runbooks/deploy-vps.md)). Decisions it relies on: ADR-0004
(AP2 re-validation), ADR-0005/0006 (payment by the platform, saved-card guardrails), ADR-0007/0012 (security model,
agent authentication, PII), ADR-0015 (OAuth server), ADR-0016 (MCP), ADR-0018 (audit), ADR-0019 (deployment).
Review it whenever a trust boundary moves: a new transport, a new outbound call, a new secret.

Section 7 lists the findings of the architecture and security review of 6 December 2026 with their status and what
each one gates. Identity linking, AP2 and saved-card payments stay switched off until the findings that gate them are
fixed.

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
| S3 | OTP brute force / SMS pumping | OTP hashed and compared in constant time; the sign-in fails after the maximum wrong codes, and a guess is answered only once it has been counted, so parallel guesses gain nothing (ADR-0015); wrong codes are capped per phone per hour across sign-ins; per-phone send throttle; codes are texted only to allowed countries (Georgia by default), at most `MaxSmsPerHour` an hour in all, with an overview alert near the limit, and at most 30 code requests an hour per network; the text names the agent, against code relay; per-IP rate limit on OAuth and sign-in endpoints (an IPv6 /64 is one client) |
| S4 | Refresh-token theft | rotation with reuse detection: reusing a rotated token revokes the link (`IdentityLinkingTests`); a resend within 30 seconds is answered as a retry with the same tokens, so a lost response does not end the link (ADR-0015 amendment) |
| S5 | **Linking to someone else's account** through a phone number the store never verified | the plugin matches the billing phone only; a first link also needs the code emailed to the store account's address; an account without an email cannot be linked; the owner is emailed about every new link (ADR-0008 amendment) |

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
| C5 | Admin surface exposed to the internet | admin API answers only on the admin host; required `ADMIN_ALLOWED_IPS` allow-list (everything but `/health`, which the agent host serves anyway) |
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
| A signed **read** can be replayed by whoever captured it | UCP makes `created` optional and puts replay protection on the `Idempotency-Key`, which only state-changing requests carry (ADR-0012); a replayed read changes nothing and needs the TLS session to have been broken first | reads start returning more than the agent already saw |
| An agent platform sending more than the per-IP limit (600 a minute) from one address is throttled whatever its per-agent limit | the limit has to sit ahead of the profile fetch, where the agent is not yet known (row A7a) | a partner needs more: raise `RateLimiting:Auth:UcpPermitLimit`ment |
| The master key is one key in a file on the server; the KMS adapters are deferred | it can now be rotated (security review M8, `docs/runbooks/rotate-master-key.md`), which bounds an exposure; a KMS would also keep it off the disk | a store needs the key held outside the server |
| Rotating the master key restarts the SMS send counts kept per phone (`phone_events`), and sign-ins in progress | those are keyed hashes of a phone, which cannot be made again without the phone; the windows are at most a day | rotation becomes routine rather than rare |
| One server: no redundancy | single-tenant v1 scope (ADR-0010); nightly off-site backups and a tested restore bound the loss to a day | a store needs an availability SLO |
| The admin console is reachable from the internet where the operator sets `ADMIN_ALLOWED_IPS=0.0.0.0/0 ::/0` | merchants without fixed IPs; the setting is required and has no default, so this is written out, never inherited; lockout, rate limits and short-lived tokens apply | use a VPN or fixed addresses; otherwise require the second factor |
| No WAF / bot protection in front of Caddy | traffic is machine-to-machine by design; per-agent limits and signatures do the gating | volumetric attacks: put a CDN/WAF in front (then extend `ReverseProxy:KnownNetworks`) |
| `Unsigned requests` can be allowed by policy | needed for early partners and the conformance suite; on by default (signatures required) and only an Admin can change it; the overview shows a standing warning while it is off | AP2 agents all sign |

## 7. Security review of 6 December 2026: findings and status

An architecture and security review read the docs, the vendored UCP schemas and the backend, and compared the code with
the UCP spec prose, the AP2 specification and the Delegate SD-JWT draft (GitHub issues #9 to #11). It found no Critical
issue in the default configuration (signed requests required, linking off, saved cards off). H1, H2 and H3 together
become Critical the moment saved-card payment is enabled.

**Gates.** A feature stays off until every finding in its row is fixed.

| Before | Findings |
|---|---|
| any go-live | H4, H5, M9, M12, M4 with M13 |
| enabling identity linking | H1, H2, M5, L2 |
| advertising AP2 | H3, M2, M11, M14, and the trust model from M1 written down |
| enabling saved cards (payment path d) | everything above, plus M1, M3, M10 |
| the next hardening pass | none outstanding: M6 to M8 and L1 to L8 have fixes, L9 is accepted (ADR-0013) |

**Findings.**

| ID | Finding | Severity | Status |
|---|---|---|---|
| H1 | The OTP attempt limit can be bypassed with parallel wrong guesses: each reads the same revision and only one failure is saved | High | Fixed: row S3, ADR-0015 |
| H2 | Identity linking trusts a phone number the platform never verified (`billing_phone` or `shipping_phone`) | High | Fixed: row S5, ADR-0008 amendment |
| H3 | A mandate approves prices and items but not the destination, fulfillment option, buyer or discount codes | High | Fixed: the whole signed checkout is compared, minus session state and offers not chosen (ADR-0013 amendment) |
| H4 | Unauthenticated callers could make the gateway fetch arbitrary URLs with no rate limit, and enrol agents without end | High | Fixed: row A7a, ADR-0012 |
| H5 | The Integrator role could read every platform secret by pointing a connector draft at its own server | High | Fixed: row C3a, ADR-0007 |
| M1 | Saved-card authorisation rests on the agent platform plus the SMS link: optional `exp`, Key Binding JWT checked only if present, unconstrained open mandates accepted | Medium (Critical with H1 and H2 if path d is on) | Fixed: a saved card needs mandates that expire soon and name merchants and items; a key-bound mandate needs its proof; the trust model is written down (ADR-0013 amendment) |
| M2 | AP2 is enforced per request, not per checkout: an agent can drop the capability at `/complete` | Medium | Fixed: AP2 is remembered on the checkout, and a store can require a mandate per payment path (ADR-0013 amendment) |
| M3 | The saved-card daily limit is per link, not per shopper | Medium | Fixed: counted per store customer, across links and agents (ADR-0006 amendment) |
| M4 | `Idempotency-Key`, UCP's replay protection, was optional | Medium | Fixed: row A3, ADR-0012 |
| M5 | SMS sign-in is open to cost abuse (any country, no global budget) and code relay (the text does not name the agent) | Medium | Fixed: row S3, ADR-0015. No CAPTCHA was added; the reason is in the ADR |
| M6 | Response signatures are not bound to the request and fail open | Medium | Fixed in part: the signature covers the echoed `Request-Id`; an unsigned response is counted and alerted on. It is still sent (ADR-0012 amendment) |
| M7 | Admin console: no second factor, admin host open to all IPs by default, no audit trail of admin actions | Medium | In part. Fixed: admin actions are written to an append-only log (ADR-0018 amendment); the IP allow-list is a required setting with no default (ADR-0019); an admin can turn on two-step sign-in with an authenticator app (ADR-0007 amendment). Open: two-step sign-in is each admin's choice, not enforced |
| M8 | One master key with no rotation path | Medium | Fixed: sealed values and vault secrets name their key, previous keys still open what they sealed, and an Admin re-seals everything under the current key (`POST /admin/master-key/reseal`); runbook `docs/runbooks/rotate-master-key.md`. The key is still a file on the server (section 6) |
| M9 | Nothing stopped the development flags reaching production; unsigned mode had no standing warning | Medium | Fixed: both flags are refused on start outside Development; the overview warns while unsigned requests are allowed |
| M10 | The audit trail can drop entries (bounded in-memory queue) | Medium | Fixed for Complete Checkout: its entry is saved with the session and written before the answer leaves (ADR-0018 amendment). Other operations are still queued, by design |
| M11 | AP2 interop is untested against a real implementation | Medium | Fixed: mandates made by the AP2 reference SDK run through the verifier (`ReferenceInteropTests`, vectors in `tests/Application.UnitTests/Ap2/Reference`) |
| M12 | Documentation behind the code: no threat model or deploy runbook, a missing ADR-0019, a session field in PLAN that was never built, a stale note in `research/ucp.md` | Medium | Fixed: this document, `docs/runbooks/deploy-vps.md` and ADR-0019 exist; PLAN §3.3 and `research/ucp.md` corrected |
| M13 | Signatures without `created` were refused, though UCP makes it optional | Medium | Fixed: ADR-0012 |
| M14 | The mandate verifier accepts delegation hops the Delegate SD-JWT draft forbids | Medium | Fixed: `aud` and `nonce` required, `aud` must name this business, `cnf` read from the delegate payload only, no Key Binding JWT after a delegated hop (ADR-0013 amendment) |
| L1 | The Host header is not pinned | Low | Fixed: request signatures are checked against the authority of `Ucp:PublicBaseUrl`, not the request's `Host`, so a request signed for another gateway does not verify here whatever `Host` carries it. `AllowedHosts` stays an operator setting (the VPS compose sets it), because the admin console is served by the same process under another host |
| L2 | Refresh-token edge cases: a lost response looks like reuse; replay is checked before PKCE; old tokens are revoked outside the transaction | Low | Fixed: ADR-0015 amendment |
| L3 | The platform webhook has no timestamp, no rate limit, and the WooCommerce secret signs both directions | Low | Fixed: the signature covers `{timestamp}.{body}` and a webhook more than five minutes off is refused; the endpoint has a per-network limit; the plugin (0.2.0) signs webhooks with its own secret. A shop set up earlier keeps the shared secret for webhooks until its admin sets a webhook secret; a platform that cannot sign a timestamp can have the check turned off (`PlatformWebhooks:TimestampHeader` empty) |
| L4 | The SSRF guard misses NAT64 and 6to4 ranges | Low | Fixed: `64:ff9b::/96`, `64:ff9b:1::/48`, `2002::/16`, Teredo `2001::/32` and the IPv4-compatible `::/96` are refused by `NetworkGuard`, whatever IPv4 address they carry |
| L5 | Redis holds replayable responses in clear for 48 hours, with no password | Low | Fixed: a stored idempotent response is sealed under the master key (`RedisIdempotencyStore`), and the VPS stack's Redis requires a password that `init.sh` / `deploy.sh` generate. The request hash and lease stay in clear; so does the catalog cache, which holds no buyer data |
| L6 | Rate limiting fails open, and nobody notices | Low | Fixed: each request admitted without the per-agent limit is counted (`ucp.rate_limit.bypassed`), and the Grafana rule `ucp-rate-limit-bypassed` warns after two minutes of it. Failing open stays the choice (ADR-0012) |
| L7 | The payment return page is unauthenticated and unthrottled | Low | Fixed: the route has a per-network limit (`PaymentReturnPermitLimit`, 30 a minute). It stays unauthenticated: the shopper's browser arrives from the payment page with nothing but the checkout id |
| L8 | No data-subject tooling | Low | Fixed: an Admin exports or erases everything held for one phone or customer reference (`POST /admin/shopper-data/export`, `/erase`; runbook `docs/runbooks/shopper-data-requests.md`). Checkouts made without a linked identity cannot be found by shopper and leave with the retention purge; what the store's own platform holds is outside the gateway |
| L9 | No AP2 Checkout Receipt is returned (UCP defines no field for one) | Low | Accepted: decision and the reason recorded in ADR-0013 (amendment of 7 December 2026); revisit when UCP defines where a receipt goes or an agent platform asks for one |

Update a row's status in the pull request that fixes it.
