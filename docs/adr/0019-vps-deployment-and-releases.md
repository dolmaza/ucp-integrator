# ADR-0019: VPS deployment and version-driven releases
Status: Accepted (Phase 11). Builds on ADR-0007 and ADR-0010.

## Context
ADR-0010 makes one VPS running docker compose with Caddy the reference target, one deployment per store. PLAN Phase 11
asks for that deployment (TLS, backups, a runbook) and a release pipeline (semver, images, SBOM). The review that came
with it (threat model, SR-1 to SR-6) found what the development compose file had never needed: behind a TLS proxy the
api saw `http` and the proxy's address, the public origin followed the Host header, secrets would sit in environment
variables, and the admin API shared a host with the agent-facing endpoints.

## Decision
**One compose bundle, images from a registry.** `deploy/vps/` holds `compose.yml`, the `Caddyfile` and the operator
scripts (`init.sh`, `deploy.sh`, `backup.sh`, `restore.sh`). The server builds nothing: it pulls
`ghcr.io/<owner>/ucp-integrator-{api,worker,ui}:<version>`, and the version pinned in `.env` is the whole
description of what runs.

**Two hosts, one Caddy.** Caddy is the only published service and terminates TLS (ACME) for:
- `UCP_DOMAIN`, for agents and shoppers: the UCP profile, REST and MCP, OAuth and sign-in pages, platform webhooks.
  `/admin*` answers 404 there.
- `ADMIN_DOMAIN`, for staff: the admin UI, with `/admin/*` and `/health` passed to the api, so the console is
  same-origin (no CORS; the UI image is built with an empty `VITE_API_URL` and calls its own origin). The
  `ADMIN_ALLOWED_IPS` allow-list (required since security review M7: the stack does not start without it, and
  opening the console to everyone has to be written out) and a strict CSP apply only here.

**Networks.** `edge` (fixed subnet, Caddy at a fixed address) carries Caddy, api, worker and ui; `internal`
(`internal: true`) carries Postgres, Redis and RabbitMQ with no route out and no host ports.

**The api trusts its proxy explicitly.** `ReverseProxy:Enabled` with `KnownProxies`/`KnownNetworks` applies
`X-Forwarded-For`/`-Proto` only from Caddy's address (one hop), so RFC 9421 `@scheme`/`@target-uri`, per-IP rate
limits and audit IPs see the real client. Outside Development `Ucp:PublicBaseUrl` must be an https origin (validated on
start) and `AllowedHosts` lists the two hosts.

**Secrets are files.** `init.sh` generates the JWT signing key, the vault master key and the bootstrap Admin into
`secrets/` (mode `0400`, owned by the containers' app user) and random service passwords into `.env`. Compose mounts
them as Docker secrets and both .NET hosts read `/run/secrets` through the key-per-file provider (a file named
`Jwt__SigningKeyPem` is `Jwt:SigningKeyPem`). Nothing secret is in an image, an environment variable or the
repository.

**Releases are cut, never implied.** CI (`ci.yml`) validates every push and pull request, including Trivy on the
images, gitleaks, and NuGet and runtime npm vulnerability audits. `release.yml` is started by hand on `main`, and only
for a commit whose CI is green. It:
1. computes the next semver from Conventional Commits since the last tag (`fix` patch, `feat` minor, `!`/`BREAKING
   CHANGE` major; a level can be forced);
2. builds the three images once;
3. scans them with Trivy (fixable HIGH/CRITICAL fail);
4. writes an SPDX SBOM per image;
5. pushes the images tagged with the version and the commit SHA;
6. tags `vX.Y.Z` and publishes a GitHub Release with the notes, the SBOMs and the deploy bundle.

`deploy.yml` (also called by the release when `DEPLOY_ENABLED` is set) runs in the `production` environment, which
has required reviewers. It copies the bundle to the server over SSH with a pinned host key, runs `deploy.sh <version>`
(pull, `up --wait`, health checks through Caddy on both hosts) and never runs two deploys at once. `rollback.yml`
redeploys an earlier version by the same path.

**Recreate with a health gate.** One server means a short restart window on deploy. The previous images stay in the
registry, so a rollback is a deploy.

**Migrations roll forward.** The api applies EF Core migrations on start; none are written to be reversed. A rollback
across a migration runs old code on the new schema, which is safe only for additive changes. So `rollback.yml` lists
the migrations added since the target tag and requires the operator to confirm they checked them. A destructive schema
change is fixed with a new version, or by restoring the backup taken before the deploy.

**Backups.** `backup.sh` takes a nightly `pg_dump` (custom format, `0600`), keeps `BACKUP_KEEP_DAYS` locally and copies
each dump off the server through any rclone remote. `restore.sh` restores one after confirmation. The vault master key
is backed up separately, never next to the dumps: a dump without it cannot reveal credentials or personal data.
Redis holds nothing that outlives its TTL and has no volume.

## Consequences
- An operator needs a VPS with Docker, two DNS names and the runbook (`docs/runbooks/deploy-vps.md`); pipeline setup is
  in `docs/cicd/PIPELINE.md`.
- No zero-downtime deploys and no redundancy. ADR-0010's single-tenant scope accepts both; an availability SLO would
  need a second host and a load balancer (rolling or blue-green).
- The master key cannot be rotated in place yet (threat model, residual risks).
- Adding a CDN or WAF in front of Caddy means extending `ReverseProxy:KnownNetworks`, or the api will ignore the
  forwarded client address.
