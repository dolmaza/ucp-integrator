# ADR-0010: Single-tenant deployment, VPS first; in-app monitoring + optional Grafana
Status: Accepted (Q3, Q7, Q8, Q19, Q21)

## Decision
- One deployment serves exactly one store, shipped as Docker images. The documented reference target is a VPS running docker compose with Caddy for TLS; DigitalOcean comes later.
- Monitoring: an in-app dashboard and an audit log, both fed by OpenTelemetry/Prometheus and Postgres. The Grafana stack is optional.
- Connector mappings are versioned: draft → test → publish, with rollback.
- The admin UI is in English and Georgian; the agent's locale is passed through to the platform.
