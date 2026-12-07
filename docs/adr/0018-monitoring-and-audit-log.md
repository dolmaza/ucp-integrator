# ADR-0018: Monitoring and the audit log
Status: Accepted (Phase 10). Builds on ADR-0007, ADR-0010 and ADR-0016.

## Context
PLAN Phase 10 asks for business metrics, an audit log of every agent call with masked payloads and an audited "reveal",
and an in-app dashboard (load, latency, errors, checkout funnel, upstream health, overview alerts). PLAN §3.9 says the
dashboard reads aggregates "via the Admin API (Prometheus query)", but ADR-0010 makes the Grafana stack (and so
Prometheus) optional: the reference VPS deployment runs without it. A dashboard that needs Prometheus would be empty on
exactly the deployments that have no Grafana to fall back on.

## Decision
**Two sinks, one write point.** Every UCP operation, over REST or MCP, passes through `UcpPipeline.ProcessAsync`
(ADR-0016). That is where it is measured and audited, so both transports are covered by one hook:
- **OpenTelemetry metrics** (meter `UcpIntegrator`), exported over OTLP when an endpoint is configured, for Grafana:
  `ucp.requests` and `ucp.request.duration` by operation, capability, transport, agent host and outcome;
  `ucp.upstream.calls` and `ucp.upstream.duration` by connector operation and outcome; `ucp.checkout.outcomes` by
  outcome (created, completed, escalated, failed); `ucp.mandate.rejections` by reason; `ucp.audit.dropped`.
  The agent tag is the profile URL's host, a bounded set in a single-tenant gateway.
- **Postgres**, which every deployment has, for the in-app dashboard and the audit log. The dashboard does **not**
  query Prometheus.

**Audit entries.** `audit_entries` holds one row per UCP operation: time, `Request-Id`, transport, operation (the
OpenRPC method name, e.g. `complete_checkout`, the same for REST and MCP), capability, agent profile URL, whether a
linked buyer was present, HTTP status, outcome (`success`, `refused` for a business answer whose messages carry an
error, `rejected` for a protocol error, `failed` for a 5xx), the first error code, the resource id and status (a
checkout's `status`), and the duration. Payloads (request and response, at most 64 KiB each) are stored twice:
- **masked**, readable by every admin role: values under personal-data keys (names, email, phone, street, locality,
  postal code, personal ID, passport, district, landmark) and secrets (credentials, tokens, mandates, signatures) are
  replaced; a phone keeps its prefix and last two digits.
- **sealed** with the PII field key (AES-GCM, purpose `audit-payload`, ADR-0007), so the database alone never reveals
  them.

Writes never slow an agent's call: entries go onto a bounded in-memory queue and a background writer inserts them in
batches. A full queue drops the entry and counts it (`ucp.audit.dropped`); a crash loses at most the queue. That is the
trade-off for an audit trail that cannot become the gateway's bottleneck or outage.

**Reveal.** `POST /admin/audit/{id}/reveal` opens the sealed payloads. It is **Admin-only** (policy
`RevealPersonalData`) and writes an `audit_reveals` row (entry, admin, time) **before** it answers; if that row cannot
be written, nothing is revealed. Reveals are listed on the entry. They hold no personal data and are kept for at least a
year, beyond the retention period, so the account of who looked outlives what they saw.

**Upstream health.** Live connector calls (not admin test runs) are counted per connector operation into one-minute
buckets in memory and added to `upstream_call_stats` (calls, failures by stage, total and max duration) every ten
seconds, from the API and the Worker alike, so several instances add up.

**Checkout funnel.** Read from `checkout_sessions`, the source of each session's progress: created, reached
`ready_for_complete` (new column `ready_at`, set the first time), completion attempted, escalated to a payment page,
completed, and failed (attempted, neither completed nor awaiting payment). Mandate rejections come from audit entries of
`complete_checkout` whose error code starts with `mandate_`.

**Overview alerts** are computed on read from the last 15 minutes: an error rate over 5% (at least 20 calls), an upstream
failure rate over 10% (at least 10 calls), dead-lettered webhooks, and a p95 latency over 2 seconds.

**Retention.** The Worker's purge (ADR-0007) deletes audit entries and upstream buckets older than the retention period
(default 90 days), and reveals older than the longer of that period and 365 days.

## Consequences
- The in-app dashboard works on every deployment; Grafana remains the place for long-range and ad-hoc analysis.
- Percentiles are computed by Postgres over audit rows of the window (up to 7 days); upstream latency shows average and
  maximum, not percentiles, because only rollups are kept.
- Audit volume is one row per agent call. At single-store volumes this is small; the retention purge bounds it.
- Changing what counts as personal data means changing the masker's key list; a payload already stored keeps the mask it
  was written with.

## Amendment (7 December 2026): Complete Checkout is not queued (security review M10)

ADR-0006 promises that every saved-card charge is audited. The queue above could not keep that promise: a full queue drops the entry, and a crash loses what is queued. For every other operation that trade stands. For Complete Checkout it does not, so its entry is now written two ways, neither through the queue.

1. **With the session.** A completion that claims its session adds its audit entry to the same unit of work. The save that marks the checkout "in progress" (and reserves a saved-card charge) inserts the entry; each later save in the request updates it to the checkout's status. A payment attempt cannot be stored without its entry. If the process stops before the call answers, the entry stays as it was last saved: an attempt left in progress reads as `failed` with `completion_interrupted`.
2. **Before the answer leaves.** When the call ends, its full record (payloads, status code, duration, error code) is written at once over that entry, by id. A completion that was refused before claiming anything has no entry to write over, and its record is inserted the same way. This write waits up to five seconds and does not use the request's cancellation, so an agent that hangs up loses nothing.

What this costs: one more database write on Complete Checkout, in line. What it does not cover:

- If the second write fails, the entry from the session's transaction remains, without payloads. The failure is logged as an error and counted in `ucp.audit.dropped`.
- A payment confirmed later by the platform (a webhook or polling after a hosted page) is not a Complete Checkout call and has no entry of its own. The order events record it.
- The audit log is still deleted by retention, and can be changed by anyone with database access. Tamper evidence is finding M7.

## Amendment (7 December 2026): the admin action log (security review M7)

The audit log above covers agent calls. Nothing recorded what admins did: a changed security policy, an approved agent, a rotated key, new payment or linking settings, a written secret. One stolen password could turn off signed requests and leave no trace of who did it.

**What is recorded.** Every command that changes how the gateway is run implements `IAdminAction` and describes itself: a stable action name (`security_policy.update`, `secret.set`, `agent.status`), its target, and the settings worth reading later. A decorator in the command pipeline writes one row per attempt once the handler has answered: when, which admin, from which address, the action, and whether it worked (with the error code when it did not). Sign-ins are recorded too, failed ones included, with the email that was tried. Session refreshes are not: they are not a decision anyone made.

**What is never recorded.** Secrets. A command builds its own description, so a password, a secret's value, an API key or a token is in the log only if someone writes it there. `secret.set` records that the value changed, not the value. The test SMS records no phone number.

**Append-only.** `admin_actions` has triggers that refuse UPDATE, DELETE and TRUNCATE for every role, the application's included. Retention does not delete from it. The row is written on its own connection, outside the action's transaction, so an action that failed and rolled back is still there as a failure.

**Reading it.** `GET /admin/admin-actions`, Admin role only, newest first, filtered by action. There is no page for it in the console yet.

**Limits.**

- The row is written after the action. If that write fails, the action stands and the failure is logged as an error. It was not made the other way round (no log, no action) because a change that succeeded would then report an error.
- Whoever owns the database can drop the triggers. That shows in PostgreSQL's own log, not in this table. Shipping the table elsewhere is the stronger answer and is not done.
- Only what passes validation is recorded. A request refused for a malformed body is not an attempt at the action.
- The address is what the gateway sees. Behind a proxy that does not forward the client address, it is the proxy's.
- The log keeps admin ids and the addresses they came from, with no end date. That is personal data about staff.

## Amendment (7 December 2026): access and erasure for one shopper (security review L8)

Nothing short of the retention purge removed a shopper's data, and nothing gathered it, so an access or erasure request meant working in the database by hand.

`POST /admin/shopper-data/export` and `/erase` (Admins, the same policy as revealing an audit entry) take a phone, a customer reference, or both, in the body so a phone never reaches an access log. The shopper's identity links are found first; through them every customer reference and phone they carry; through those the checkouts, orders, order webhooks, sign-ins and audit entries.

- **Export** returns all of it with sealed payloads opened. It is recorded in the admin action log (phone masked), not as an audit reveal per entry.
- **Erase** deletes links (and their tokens), sign-ins, phone events, order snapshots and webhook payloads, and removes the sealed payloads of audit entries. The audit entry itself stays, masked: it is the record that a payment call happened. Checkouts and orders stay without the link or customer reference.
- A charge from the last day keeps its customer reference, because the daily saved-card limit (ADR-0006) counts by it; the answer says how many, and a second erasure a day later clears them.
- A guest checkout cannot be found by shopper. Its only personal data is in its sealed snapshot, and the retention purge removes it.

Runbook: `docs/runbooks/shopper-data-requests.md`.
