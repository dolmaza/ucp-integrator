# Runbook: run UCP Integrator on a VPS

One store, one server, Docker Compose, Caddy for TLS (ADR-0010, ADR-0019). The files are in
[`deploy/vps/`](../../deploy/vps/); releases and the deploy workflow are described in
[`docs/cicd/PIPELINE.md`](../cicd/PIPELINE.md).

```
            agents.example.ge                          admin.example.ge
  agents ──► (UCP profile, REST, MCP, OAuth,    staff ──► (admin UI; /admin/* and /health
              sign-in pages, platform webhooks)            to the api; required IP allow-list)
                         │                                        │
                         └──────────────► Caddy :443 ◄────────────┘
                                            │ edge network 172.30.0.0/24
                             ┌──────────────┼──────────────┐
                            api          worker            ui
                             └──────┬───────┘
                                    │ internal network (no internet, no host ports)
                          Postgres · Redis · RabbitMQ
```

> Merchants on DigitalOcean are built, turned off and on, and removed by scripts:
> [on-demand-merchants.md](on-demand-merchants.md). Sections 1 and 2 below are for a server you build by hand;
> the rest applies to both.

## 1. Server

| | Minimum | Comfortable |
|---|---|---|
| CPU / RAM | 2 vCPU / 4 GB | 4 vCPU / 8 GB |
| Disk | 40 GB SSD | 80 GB SSD (backups kept on the server too) |
| OS | Ubuntu 24.04 LTS, Docker Engine 27+ with the compose plugin | |

1. Create a non-root user for deploys (`deploy`), add it to the `docker` group, and allow SSH by key only
   (`PasswordAuthentication no`, `PermitRootLogin no`).
2. Firewall: allow 22 (ideally only from your addresses), 80 and 443 (TCP) and 443 (UDP, HTTP/3). Nothing else:
   Postgres, Redis and RabbitMQ have no host ports.
   ```bash
   sudo ufw allow OpenSSH && sudo ufw allow 80/tcp && sudo ufw allow 443 && sudo ufw enable
   ```
3. Unattended security updates: `sudo apt install unattended-upgrades`.
4. DNS: two A (and AAAA) records pointing at the server, e.g. `agents.example.ge` and `admin.example.ge`.
   They must resolve before the first start, or Let's Encrypt cannot issue the certificates.

## 2. First install

```bash
sudo mkdir -p /opt/ucp-integrator && sudo chown deploy: /opt/ucp-integrator && cd /opt/ucp-integrator
# The deploy bundle of the release you install (or copy deploy/vps/ from the repository at that tag).
curl -fsSL https://github.com/dolmaza/ucp-integrator/releases/download/v1.0.0/ucp-integrator-vps-1.0.0.tar.gz \
  | tar -xz --strip-components=1
./init.sh you@example.ge        # secrets/ (JWT key, vault master key, first Admin) and .env with service passwords
nano .env                       # UCP_VERSION, UCP_DOMAIN, ADMIN_DOMAIN, ACME_EMAIL, ADMIN_ALLOWED_IPS
```

`ADMIN_ALLOWED_IPS` is required: the networks that may open the admin console, as space-separated CIDRs (the office,
a VPN). The stack does not start without it. If the people who run the console have no fixed address, put it behind a
VPN, or write `ADMIN_ALLOWED_IPS=0.0.0.0/0 ::/0` to open it to everyone and turn on two-step sign-in for every admin.

**Upgrading an install from before this was required:** `deploy.sh` stops, before changing anything, until `.env` has
the line. To keep the old behaviour, add `ADMIN_ALLOWED_IPS=0.0.0.0/0 ::/0`.

If the GHCR packages are private, log the server in once with a token that has only `read:packages`:
`echo <token> | docker login ghcr.io -u <github user> --password-stdin`.

Start it:

```bash
./deploy.sh 1.0.0               # pulls, starts, waits for health through Caddy
sudo cat secrets/bootstrap-admin-password
```

Open `https://admin.example.ge`, sign in as the e-mail you gave `init.sh` with that password, and choose a new one.
The bootstrap account is created only while no Admin exists, so the password file is inert afterwards; compose
still mounts it, so overwrite it with random text rather than deleting it.
Then follow the [merchant onboarding guide](merchant-onboarding.md).

**Back up `secrets/vault-master-key` now**, to a password manager or a second location that is not where the database
backups go. Stored platform credentials, signing keys and personal data in the database are encrypted with it;
a database backup without the key cannot be read, and a lost key cannot be recovered.

## 3. What runs

| Service | Image | Notes |
|---|---|---|
| caddy | `caddy:2.10-alpine` | the only published ports; certificates in the `caddy_data` volume |
| api | `ghcr.io/dolmaza/ucp-integrator-api:<version>` | migrates the database on start; trusts `X-Forwarded-*` only from Caddy's fixed address |
| worker | `…-worker:<version>` | outbox relay, order webhooks to agents, polling, pending-order timeout, retention purge |
| ui | `…-ui:<version>` | static admin console (nginx) |
| postgres | `postgres:18.1` | the `pgdata` volume is the only state that matters (plus `secrets/`) |
| redis | `redis:8.4-alpine` | caches, idempotency keys, rate limits; no persistence |
| rabbitmq | `rabbitmq:4.2-alpine` | the Worker's bus; durable queues in the `rabbitmq` volume |

Secrets reach the api and worker as files under `/run/secrets` (`Jwt__SigningKeyPem`, `KeyVault__MasterKey`,
`Bootstrap__Admin__*`), never as environment variables. Other settings are in `.env` and `compose.yml`.

## 4. Deploy a new version

Normally the **release** workflow deploys to each merchant that is on, after a required reviewer approves that merchant's environment
(see [PIPELINE.md](../cicd/PIPELINE.md)). By hand, on the server:

```bash
cd /opt/ucp-integrator
# Take the new version's compose file and scripts first (they can change between releases).
curl -fsSL https://github.com/dolmaza/ucp-integrator/releases/download/v1.1.0/ucp-integrator-vps-1.1.0.tar.gz \
  | tar -xz --strip-components=1
./backup.sh                     # a fresh dump before the api migrates the schema
./deploy.sh 1.1.0
```

Downtime is a few seconds while the api container is recreated. Agents retry with their `Idempotency-Key`, so a
request cut off mid-flight is safe to repeat.

## 5. Roll back

Run the **rollback** workflow with the earlier version, or on the server `./deploy.sh <earlier version>`.

The api migrates the database **forward** on start and migrations are never reversed. So:

- **No migration since the earlier version** (the rollback workflow lists any it finds): redeploying is enough.
- **A migration was added**: the earlier code may not run on the newer schema. Either roll **forward** with a fix
  (preferred), or restore the backup taken before the upgrade and then deploy the earlier version:
  ```bash
  ./restore.sh /var/backups/ucp-integrator/ucp_integrator-<before the upgrade>.dump
  ./deploy.sh <earlier version>
  ```
  Orders and checkout sessions created since that backup exist only on the platform afterwards; order webhooks
  resume from the platform's state through polling.

## 6. Backups

```bash
sudo crontab -u deploy -e
# 02:15 every night; keep 14 days here, copy each dump off the server (any rclone remote).
15 2 * * * BACKUP_REMOTE=offsite:ucp-backups /opt/ucp-integrator/backup.sh >> /var/log/ucp-backup.log 2>&1
```

| What | Where | How |
|---|---|---|
| Database | `/var/backups/ucp-integrator/*.dump` (+ `BACKUP_REMOTE`) | `backup.sh`, nightly |
| `secrets/` (above all `vault-master-key`) | password manager / separate vault | once at install, again after any change |
| `.env` | with the secrets | after edits |
| Caddy certificates | `caddy_data` volume | not needed: reissued automatically |
| Redis | — | holds nothing that outlives a TTL |

**Test a restore** every quarter on a scratch server: install the same version with the same
`secrets/vault-master-key`, `./restore.sh <dump>`, sign in, open Security → Secrets and Audit (a record opens only
if the key matches).

## 7. Operate

| Task | Command |
|---|---|
| Status | `docker compose ps` |
| Logs (JSON) | `docker compose logs -f --since 10m api worker` |
| Readiness | `curl -fsS https://admin.example.ge/health` |
| UCP profile | `curl -fsS https://agents.example.ge/.well-known/ucp \| jq .ucp.capabilities` |
| Restart one service | `docker compose restart worker` |
| Database shell | `docker compose exec postgres psql -U ucp ucp_integrator` |
| Ship telemetry | set `OTEL_ENDPOINT` in `.env` to your OTLP collector, then `docker compose up -d` |

The in-app **Monitoring** and **Audit** pages work without any external stack (ADR-0018). For Grafana, run a
collector somewhere and point `OTEL_ENDPOINT` at it; the dashboards and alert rules are in `deploy/grafana/`.

## 8. Rotate secrets

| Secret | How | Effect |
|---|---|---|
| Signing keys (profile, `merchant_authorization`, webhooks) | console: Security → Signing keys → Rotate | old key stays published until it retires; nothing to do on the server |
| Platform credentials, SMS API key | console: Security → Secrets | write-only; takes effect immediately |
| Admin JWT key | replace `secrets/jwt-signing-key.pem` (see `init.sh`), `docker compose up -d --force-recreate api worker` | every admin is signed out |
| Redis password | change `REDIS_PASSWORD` in `.env`, then `docker compose up -d` | brief restart; the catalog cache, rate-limit counts and stored idempotent responses start empty |
| Postgres / RabbitMQ password | change it in the service (`ALTER USER ucp PASSWORD …` / `rabbitmqctl change_password ucp …`), then in `.env`, then `docker compose up -d` | brief restart |
| Vault master key | [rotate-master-key.md](rotate-master-key.md): new key in, old key listed as previous, re-seal, old key out | two short restarts; sign-ins in progress start again |

## 9. Troubleshooting

| Symptom | Look at |
|---|---|
| `deploy.sh` says the stack did not become healthy | the printed api/worker logs; a missing secret file names the setting (`Jwt:SigningKeyPem must be configured …`) |
| Certificates not issued | DNS for both names points here; ports 80/443 open; `docker compose logs caddy` |
| Admin host answers 403 | your address is outside `ADMIN_ALLOWED_IPS` (only `/health` is open to everyone, for `deploy.sh`) |
| `/admin/...` on the agent host answers 404 | by design: the admin API is served only on the admin host |
| Agents get `signature_invalid` only in production | a proxy in front of Caddy (a CDN) changing the host or path; the api trusts forwarded headers from Caddy only |
| Order webhooks pile up | Monitoring → Webhooks (dead letters, replay); `docker compose logs worker` |
