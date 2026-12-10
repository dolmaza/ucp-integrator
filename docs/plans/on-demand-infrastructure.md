# Plan: infrastructure as code and on-demand merchants

Status: proposed, 2026-12-10. Follows the New Room "On-demand production playbook"; differences are listed in
section 2. Builds on ADR-0010 (one deployment per store) and ADR-0019 (VPS bundle and releases).

## 1. Goal

- Every merchant deployment is created from code with OpenTofu and one command.
- A merchant can be switched off to $0 on DigitalOcean (`down.sh <merchant>`) and brought back with its data,
  credentials and certificates (`up.sh <merchant>`).
- Adding a merchant is `new-merchant.sh <name>` and `up.sh <name>`; connector setup stays in the admin console.

## 2. Decisions

| # | Decision | Why |
|---|---|---|
| D1 | One Droplet per merchant, one reusable `live` module, one tfvars file and one state per merchant | Keeps ADR-0010/0019 isolation; one merchant goes down without touching another |
| D2 | DigitalOcean. The current hand-built server holds nothing to keep: no data cutover, it is deleted at the end | Reuses New Room's stack and scripts |
| D3 | Hostnames `agents.<merchant>.<zone>` and `admin.<merchant>.<zone>` in one zone we own; the zone is a variable | OpenTofu can repoint DNS on every up. The domain is not bought yet: prerequisite for phase 3 |
| D4 | Zone on Cloudflare, DNS only (not proxied). Caddy keeps ACME | No change to the api's proxy trust, `ADMIN_ALLOWED_IPS` or RFC 9421 signatures |
| D5 | `caddy_data` is parked on down and restored on up. It holds private keys, so it is kept with the secrets on the operator's machine, not on R2 | Let's Encrypt allows 5 identical certificates a week |
| D6 | RabbitMQ is not parked. `down.sh` stops the api, waits for an empty outbox and work queue, and stops if the `.parked` queue is not empty (override flag) | ADR-0014: every message is in Postgres first |
| D7 | Secrets are generated and kept on the operator's machine in `~/.ucp-integrator/<merchant>/`, master copies in a password manager. Read through one helper so a vault can replace the folder later | ADR-0019: the master key is never beside the dumps |
| D8 | `up` and `down` run locally, not in CI | CI would need the vault keys |
| D9 | OpenTofu with encrypted state in an R2 bucket | Same as New Room |
| D10 | No block volume. Down dumps to R2, up restores; `backup.sh` runs nightly to R2 while live | Nothing is billed while off |
| D11 | CI deploys stay. One GitHub Environment per merchant; `up.sh`/`down.sh` keep its host, host key and `LIVE` variable current. A release deploys to live merchants only; a merchant coming up installs the latest release unless `--version` | Keeps the reviewer gate and the rollback migration check |
| D12 | `deploy/vps/` stays the generic self-hosting bundle; `infra/` consumes it unchanged | It is the reference deployment (ADR-0010) |
| D13 | Size and region are per-merchant variables, default `s-2vcpu-4gb` in `fra1`, fallback `ams3` | Runbook minimum; New Room met a capacity failure in `fra1` |
| D14 | Down is manual. `status.sh` lists every merchant, its state and monthly cost | |
| D15 | Retention: last three final dumps per merchant, nightly dumps 14 days. `remove-merchant.sh` deletes a merchant's R2 prefix and GitHub Environment after typing its name; local secrets are deleted by hand | |
| D16 | First merchant is `demo`, with the mock shop on the same Droplet as an optional overlay. The mock shop becomes a fourth released image | A demo needs a store; also the permanent test subject for the cycle |

Not needed from the playbook: image parking and the registry (images are in GHCR), the closed-page Worker, the
Origin Certificate, file buckets, a migrator image (the api migrates on start), the Brevo IP step.

## 3. Layout

```
infra/tofu/foundation/        kept forever: one R2 backups bucket per merchant + lifecycle, DO project, deploy key
infra/tofu/live/              per merchant, destroyed on down: VPC, firewall, Droplet (cloud-init), 2-3 DNS records
infra/merchants/<name>.tfvars merchant name, size, region, admin_allowed_ips, mock_shop = true|false
tools/infra/lib.sh            secret paths, load_tofu_env, tofu_in, plan_and_apply, jq wrapper (phase 3 adds merchant targeting, r2, ssh)
tools/infra/new-merchant.sh   tfvars file, local secrets (init logic, never overwrites), GitHub Environment
tools/infra/up.sh  down.sh  status.sh  remove-merchant.sh  allow-my-ip.sh
deploy/vps/park.sh  unpark.sh run on the Droplet: dump + caddy_data to R2; restore them
deploy/vps/compose.mock-shop.yml  overlay for demo merchants
```

State keys: `foundation/terraform.tfstate` and `merchants/<name>/terraform.tfstate` in `ucp-integrator-tfstate`.
R2 backups: one bucket per merchant, `ucp-integrator-backups-<merchant>/{nightly,final}/`, so a Droplet's
token can later be limited to its own merchant's dumps. The foundation stack makes a bucket for every file in
`infra/merchants/`.

### Flows

**down.sh <merchant>** (`--dry-run` does everything except stopping and destroying)
1. Set the environment's `LIVE=false` so no deploy starts.
2. Stop caddy and the api. Wait until `outbox_messages` has no unpublished rows and the work queue is empty; check
   the `.parked` queue.
3. `park.sh`: `pg_dump -Fc` to `final/`. Copy the dump and an archive of `caddy_data` to the operator's machine.
4. Gate: this machine's vault and JWT keys are the server's, the dump is in R2 with a matching sha256, and
   `pg_restore --list` reads it. Fail here and the stack is restarted.
5. Confirm by typing `<merchant>`, then `tofu destroy` on that merchant's `live` state.

**up.sh <merchant> [--version X] [--dump name]**
1. `tofu apply` on `live`: Droplet with cloud-init (Docker, deploy user, ufw, rclone, unattended upgrades), DNS records.
2. Wait for SSH and for both names to resolve to the new address.
3. Copy the release bundle, `.env` and `secrets/` from the local merchant folder; fix ownership (uid 1654).
4. `unpark.sh`: restore `caddy_data`; start Postgres alone; restore the newest final dump if one exists.
5. `deploy.sh <version>`: pull, start, health through Caddy on both hosts (the api migrates forward).
6. Install the nightly backup cron with the R2 remote.
7. Write host, host key and `LIVE=true` to the GitHub Environment (phase 5); print the admin URL.

Every step checks first, so a failed `up.sh` is fixed and run again.

## 4. Phases

One pull request each. Each ends with a check.

1. **Facts and prerequisites.** Buy the domain, put the zone on Cloudflare. Create by hand: the state bucket and its
   token, the Cloudflare token (R2 edit, DNS edit, zone read), the DigitalOcean token, the R2 backups token, the
   state passphrase, the deploy key (`infra/README.md`). Measure the stack's memory. Check `use_lockfile` on R2.
   - Done when the numbers are written here and `tofu.env.example` lists every key.
2. **Foundation and tooling.** `infra/tofu/foundation`, `lib.sh`, `tofu.sh`, `tofu.env.example`. Port New Room's
   Windows fixes (CRLF stripping, `jq` wrapper, `MSYS_NO_PATHCONV`).
   - Done when `tofu plan` on foundation is clean after apply and each backups bucket has its lifecycle rule.
   - Status: written and validated offline; not applied yet (needs the tokens).
3. **Live module, up and down for one merchant.** `infra/tofu/live` with cloud-init, `new-merchant.sh`, `up.sh`,
   `down.sh`, `status.sh`, `park.sh`, `unpark.sh`. Secrets generation moves from `init.sh` on the server to
   `new-merchant.sh` locally; `init.sh` stays for self-hosters.
   - Done when a `demo` merchant comes up from nothing, an Admin signs in, a stored secret still opens after a down
     and an up, and the certificate serial is unchanged across the cycle.
   - Status: written. Both stacks validate offline; `park.sh` and `unpark.sh` passed a full local run against the
     development stack (dump, refusal to overwrite data, checksum refusal, restore, api healthy on the restored
     database). Nothing has run against DigitalOcean or Cloudflare yet.
4. **Mock shop for demo merchants.** Fourth image in `ci.yml` and `release.yml` (scan, SBOM); `compose.mock-shop.yml`
   and a Caddy site `shop.<merchant>.<zone>` that serves only the hosted payment page paths; the mock shop's API is
   reachable on the edge network only.
   - Done when the demo merchant's mock-shop connector passes "Test all operations" and is published.
   - Status: written. The overlay is switched on by `COMPOSE_FILE` in the merchant's `.env`, so `deploy.sh` and the
     other scripts need no change. Compose renders with and without it and Caddy validates both Caddyfile shapes;
     not run on a server yet.
5. **Workflows per merchant.** `deploy.yml` and `rollback.yml` take a merchant and use its Environment;
   `release.yml` deploys to every Environment with `LIVE=true`. Each starts with a "merchant is live" step.
   - Done when a release skips a sleeping merchant and deploys to a live one after approval.
   - Status: written. The list of live merchants is one repository variable, `LIVE_MERCHANTS`, rather than a flag
     per Environment: a workflow cannot list Environments without an extra token. The deploy job opens the
     merchant's firewall to its runner for the job (`DO_FIREWALL_TOKEN`). Workflows pass actionlint; no run yet.
6. **Prove the cycle, retire the old server, document.** Full down and up of `demo` with a published connector and a
   completed order; record timings and cost. Delete the hand-built Droplet and its firewall (confirmed by hand).
   New ADR-0020 recording D1 to D16; update `deploy-vps.md`, `PIPELINE.md` and `merchant-onboarding.md`; add a
   runbook `on-demand-merchants.md`; add `remove-merchant.sh`.
   - Done when no document names the hand-built server as current and the billing page shows only what `status.sh` lists.
   - Status: ADR-0020, `docs/runbooks/on-demand-merchants.md` and `remove-merchant.sh` are written. Still open: the
     full down and up of `demo` with timings, and deleting the hand-built Droplet. Both wait on the one-time setup,
     the domain and a first release.

## 5. Facts (phase 1)

Measured 2026-12-11 on the development compose stack, idle after start (`docker stats`):

| Container | Memory |
|---|---|
| api | 122 MiB |
| worker | 123 MiB |
| rabbitmq | 131 MiB |
| postgres | 63 MiB |
| mock-shop | 33 MiB |
| redis | 13 MiB |
| **Total** | **about 485 MiB** |

Caddy and the ui (nginx) add a few tens of MiB. Idle, the stack fits `s-1vcpu-2gb` ($12 a month); under load it is
not measured, so the default stays `s-2vcpu-4gb` and the 2 GB size is tried on the demo merchant in phase 3.

- `use_lockfile` on R2 works with OpenTofu 1.10: New Room's state runs on the same backend settings.
- The DigitalOcean account already holds the operator's SSH key (New Room's stack owns it), so this foundation manages
  only the deploy key and the Droplets take the operator's key by fingerprint.
- No DigitalOcean project named `ucp-integrator` exists yet.
- The repository has no release yet. `up.sh` installs a released version, so the first up needs one release cut.
- Whether the GHCR images are public is not known; `up.sh` signs a Droplet in when `GHCR_READ_TOKEN` is set.
- The mock shop image is already built and scanned in `ci.yml`; phase 4 only adds it to `release.yml`.

## 6. Risks and open points

- **One backups token for all merchants' buckets** for now. Per-merchant tokens need the Cloudflare token to hold
  "API Tokens: Edit" or a manual step per merchant; decide in phase 3.

- **The domain** blocks phase 3 onward. Phases 1 and 2 can start without it.
- **DNS propagation on up.** Caddy asks for certificates only when none are restored; a first-ever up must wait for
  the records to resolve. Short TTL (60 s) on the records.
- **The mock shop keeps its data in memory.** After an up it has no carts or orders, so demo orders from before the
  down exist only in the gateway. Acceptable for a demo; the cycle proof places a new order after the up.
- **Version skew on restore.** A merchant that slept through releases migrates several versions at once. Migrations
  only roll forward and the final dump stays in R2.
- **`ADMIN_ALLOWED_IPS` and the firewall's SSH rule** hold the operator's address, which changes. `allow-my-ip.sh`
  updates the firewall; the allow-list is a tfvars value pushed to `.env` on up.
- **Secrets exist on one machine** until the vault follow-up. The password manager copy is the recovery path; `up.sh`
  refuses to start if the local vault key's fingerprint differs from the one recorded at the last down.
- **Cost.** Live: about $24 a month per merchant at the default size, billed hourly. Off: $0 on DigitalOcean, R2
  within its free 10 GB. No reserved IPs: they bill while unattached.

## 7. Out of scope

Seeding connectors from scripts, a secrets vault, Cloudflare proxying, automatic idle shutdown, merchants on their
own domains (possible later by CNAME; changes the `Ucp:PublicBaseUrl` identity agents enrolled against).
