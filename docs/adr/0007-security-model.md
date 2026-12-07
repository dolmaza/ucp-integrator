# ADR-0007: Security model
Status: Accepted (Q6, Q12, Q13, Q20). Agent authentication specifics: ADR-0012.

## Decision
- **Agents:** RFC 9421 signatures verified against the keys in the agent's UCP profile. An agent registry (allow / deny / pending approval) with per-agent rate limits, plus optional API keys.
- **Keys and secrets:** `IKeyVault`, a local AES-GCM store by default with pluggable KMS adapters. It holds the ES256 signing keys (rotated, retired keys stay published until expiry) and the platform credentials.
- **Secrets are bound to hosts** (added after the security review, finding H5). A connector's base URL and its `secretRef` are both chosen by the Integrator, who could otherwise point a draft at their own server and read any secret, among them the WooCommerce HMAC secret that authorises saved-card charges. Each secret now lists the hosts it may be sent to, and only an Admin sets that list; the connector engine gets a secret (or signs with it) only for those hosts. A secret with no host, which is how new ones start and how the gateway's own secrets stay, never reaches a connector. On upgrade the migration binds the live connector's secret to the hosts that connector already calls.
- **Admin:** local ASP.NET Core Identity accounts only, with JWT and rotating refresh tokens. Roles: Admin / Integrator / Viewer.
- **PII:** field-level encryption, masked in the UI and logs, configurable retention (default 90 days). Revealing PII is audited.

## Amendment (Phase 1, 2026-12-04): admin authentication specifics
Backend constitution §9.4 lists OAuth (Google/Facebook), self-registration and
forgot/reset-password as always-exposed flows. For this product they are **not built**:
the admin surface is a single-tenant back office whose accounts are created by an Admin,
and ADR-0007 already chose local accounts only (OIDC SSO is the deferred alternative).
- **Flows:** login · refresh · logout · change password · current admin. A forgotten
  password is reset by another Admin (user management, `settings` slice); there is no
  email channel to send reset links.
- **First run:** one bootstrap Admin from `Bootstrap:Admin:*`, created only while no admin
  exists, flagged `MustChangePassword`. Its access token carries `pwd_change`; the default
  and fallback authorization policies reject it everywhere except `me` and `change-password`.
- **Tokens:** ES256 access tokens (15 min). Opaque refresh tokens stored as SHA-256 hashes,
  rotated on every use, grouped in families; reuse of a consumed token revokes the family.
  Changing the password revokes every family of the account.
- **Refresh transport:** an HttpOnly, Secure, SameSite=Strict cookie scoped to
  `/admin/auth`, never a response body, so page scripts cannot read it. The access token
  lives only in the admin UI's memory.
- **Idempotency-Key** is not applied to the auth endpoints: replaying a stored login or
  refresh response would hand out already-rotated tokens. It arrives with the first
  business write endpoint.
- Login is rate-limited per client IP and accounts lock for 15 min after 5 failures;
  unknown emails, wrong passwords and locked accounts return the same error.
