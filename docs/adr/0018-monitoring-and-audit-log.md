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
