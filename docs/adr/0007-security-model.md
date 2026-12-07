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

## Amendment (7 December 2026): two-step sign-in for admins (security review M7)

An admin signed in with a password alone. One phished password could turn off signed requests or turn on saved cards.

**What an admin can do now.** Under the account menu, "Two-step sign-in" sets up an authenticator app (TOTP, RFC 6238: six digits, 30 seconds). The console shows a set-up key and an `otpauth://` link, and turns two-step on once the admin enters a code from the app. Ten recovery codes are shown once; each signs in one time without the app.

**Signing in.** The password is checked first. Only when it is right does the gateway ask for the code (`401 Auth.SecondFactorRequired`), so the second step tells a guesser nothing a correct password did not. A wrong code counts toward the same lockout as a wrong password (five failures, fifteen minutes). No session starts until both are right.

**Turning it on ends every other session**, as a password change does: a session someone else already holds does not outlive it. **Turning it off needs the password again**, and forgets the key and the recovery codes.

All three steps, and every sign-in, are in the admin action log.

**Limits, stated plainly.**

- **It is a choice, not a rule.** An admin who never sets it up still signs in with a password. Requiring it for the Admin role needs a forced set-up screen like the forced password change, and a way back in for an admin who loses both the phone and the codes. Neither is built.
- **No way back in without the codes.** There is no reset from the console. Someone with database access must clear `two_factor_enabled` on the account.
- **The key is stored as ASP.NET Identity stores it**: readable in `admin_user_tokens`. Whoever reads the database can make codes. They can already read everything else there.
- **A code can be used twice within its window.** A code seen over the admin's shoulder works for up to about a minute and a half.
- **No QR code.** The console shows the key to type and a link that opens an authenticator on the same device. A QR code needs a library the console does not have.

## Amendment (7 December 2026): the master key can be rotated (security review M8)

The vault, the sealed columns and the keyed hashes all derived from one key, and nothing recorded which key had sealed a value, so the key could not be changed without losing everything it protected.

- **Key ids.** A key's id is eight hex characters derived from the key itself (HKDF), so no deployment has to name its keys. A sealed column value is now `pii2:<key id>:…`, and a vault secret has a `key_id` column. Values from before (`pii1:…`, `key_id` null) name no key and are tried against every key held.
- **Previous keys.** `KeyVault:PreviousMasterKeys` lists keys that open what they sealed and seal nothing. The current key seals everything new.
- **Re-seal.** `POST /admin/master-key/reseal` (Admins, in the admin action log) rewrites every vault secret and every sealed column under the current key, in batches, changing a row only if it still holds what was read. `GET /admin/master-key` counts values by key id. The list of sealed columns is in `MasterKeyRotation.Columns`; a test fails when a column named as sealed is not on it.
- **Hashes.** A keyed hash cannot be re-sealed. An identity link's phone hash is made again from the phone in its sealed profile. One-time-code hashes and the per-phone send history are not: sign-ins in progress start again and the send counts restart (threat model, section 6).
- **Not done.** The key is still a file on the server; the KMS adapters remain deferred. The re-seal is called over the API, with no console page.

Runbook: `docs/runbooks/rotate-master-key.md`.

## Amendment (7 December 2026): stored idempotent responses are sealed, and Redis has a password (security review L5)

The response kept for an `Idempotency-Key` retry includes what the agent was answered, buyer details among it, and sat in Redis in clear for the retention period (48 hours). Redis had no password; only the internal network reaches it.

- The stored response is sealed with the master key, like the sealed columns (purpose `idempotency/response`). The request hash and the lease owner stay in clear, because the compare-and-set scripts read them.
- An entry that cannot be opened (its key was rotated out) answers the retry as "store unavailable" (503). The request ran once already; it is not run again. Entries stored in clear before this change are still replayed until they expire.
- The VPS stack's Redis requires a password (`REDIS_PASSWORD`), generated by `init.sh` on a new install and by `deploy.sh` on an existing one.
- A master key rotation does not re-seal these entries; the runbook says to keep the previous key for 48 hours.
