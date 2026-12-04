# ADR-0007: Security model
Status: Accepted (Q6, Q12, Q13, Q20)

## Decision
- **Agents:** RFC 9421 signatures verified against the keys in the agent's UCP profile. An agent registry (allow / deny / pending approval) with per-agent rate limits, plus optional API keys.
- **Keys and secrets:** `IKeyVault`, a local AES-GCM store by default with pluggable KMS adapters. It holds the ES256 signing keys (rotated, retired keys stay published until expiry) and the platform credentials.
- **Admin:** local ASP.NET Core Identity accounts only, with JWT and rotating refresh tokens. Roles: Admin / Integrator / Viewer.
- **PII:** field-level encryption, masked in the UI and logs, configurable retention (default 90 days). Revealing PII is audited.
