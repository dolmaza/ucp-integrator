# Runbook: merchants on demand

For the operator who runs merchants on DigitalOcean with the scripts in `tools/infra/` (ADR-0020). Each merchant is
one Droplet running the bundle of [deploy-vps.md](deploy-vps.md); this runbook covers building it, turning it off
and on, and removing it. The one-time setup of tokens and keys is in [infra/README.md](../../infra/README.md).

Run everything from the repository's root in Git Bash (Windows) or a shell (macOS, Linux).

| Task | Command | Takes |
|---|---|---|
| See what is on, parked and billed | `tools/infra/status.sh` | seconds |
| Add a merchant | `new-merchant.sh`, foundation apply, `up.sh` | about 15 minutes |
| Turn a merchant off | `tools/infra/down.sh <merchant>` | a few minutes |
| Turn it on again | `tools/infra/up.sh <merchant>` | about 10 minutes |
| Your address changed | `tools/infra/allow-my-ip.sh <merchant>` | seconds |
| Remove a merchant for good | `tools/infra/remove-merchant.sh <merchant>` | a minute |

The times are estimates until the first full cycle is measured.

## 1. Add a merchant

```bash
tools/infra/new-merchant.sh acme owner@acme.example      # add --mock-shop for a demo merchant only
git add infra/merchants/acme.tfvars && git commit -m "feat(infra): add merchant acme"
tools/infra/tofu.sh foundation apply                     # its backups bucket
tools/infra/up.sh acme
```

`new-merchant.sh` writes the merchant's file, generates its secrets in `~/.ucp-integrator/merchants/acme/` and
creates its GitHub environment. **Copy that folder to the password manager before the first up.** It holds the
vault master key; without it no dump of this merchant can ever be read.

A name is 2 to 20 lowercase letters, digits and hyphens. It becomes the hostnames `agents.<name>.<zone>` and
`admin.<name>.<zone>`, so it cannot change later.

When `up.sh` ends it prints the console's address. The first Admin signs in with the e-mail given to
`new-merchant.sh` and the password in `secrets/bootstrap-admin-password`. Connecting the store goes on in
the console: [merchant onboarding](merchant-onboarding.md).

## 2. Turn a merchant off

```bash
tools/infra/down.sh acme --dry-run     # optional rehearsal: stops nothing, destroys nothing
tools/infra/down.sh acme
```

You type `down` before the stack stops, and the merchant's name before anything is destroyed. Between the two the
script proves that the data is safe (the gate, below). After it, DigitalOcean bills nothing for this merchant.

What is kept, and where:

| What | Where |
|---|---|
| The database | `ucp-integrator-backups-<merchant>/final/` on R2 (the last three), and a copy in `~/ucp-integrator-park/<merchant>/` |
| `secrets/` and `.env` | `~/.ucp-integrator/merchants/<merchant>/` and your password manager |
| Caddy's certificates | `~/.ucp-integrator/merchants/<merchant>/caddy-data.tgz` |

While a merchant is off, agents and shoppers get no answer, order webhooks from the store platform are lost, and
releases skip it.

## 3. Turn it on again

```bash
tools/infra/up.sh acme                       # the latest release and the newest final dump
tools/infra/up.sh acme --version 1.4.0       # a given release
tools/infra/up.sh acme --dump <name>         # a given dump from final/
```

The Droplet is new and has a new address; DNS follows within a minute. The api migrates the restored database
forward if the release is newer than the dump.

## 4. The gate

`down.sh` destroys only when all of this holds, and starts the stack again if any of it fails:

- this machine's vault master key and JWT key are the ones the server runs with;
- the Worker emptied the outbox and its queue, and the `.parked` queue is empty;
- the dump is on R2 and on this machine with the same checksum, and `pg_restore --list` reads it;
- Caddy's certificates are copied to this machine.

`up.sh` refuses a dump taken with another vault master key, and refuses a fresh install when this machine has
parked data for the merchant but the bucket shows no dump.

## 5. Releases and rollbacks

A release deploys to every merchant that is on, after you approve each one's environment, and skips the rest
([PIPELINE.md](../cicd/PIPELINE.md)). A rollback names one merchant. `down.sh` and `remove-merchant.sh` refuse to
start while a release, rollback or deploy is running.

## 6. Remove a merchant

```bash
tools/infra/down.sh acme                 # it must be off first
tools/infra/remove-merchant.sh acme
git add -A infra/merchants && git commit -m "feat(infra): remove merchant acme"
```

This deletes the merchant's dumps and bucket on R2, its state and its GitHub environment. It cannot be undone. This
machine keeps its copies of the secrets and the last dumps unless you add `--delete-local`.

## 7. When something goes wrong

| Symptom | Cause and fix |
|---|---|
| `down.sh` stops because the `.parked` queue is not empty | Messages failed for good and a down would drop them. Decide whether they matter, then run again with `--allow-parked` to go on without them |
| `down.sh` times out waiting for the outbox | The Worker is not publishing (broker down, or a poison message). The stack was started again; read `docker compose logs worker` on the server |
| `down.sh` says the server's secret is not the one on this machine | The key was rotated on the server only. Copy the server's file here and to the password manager, then run again |
| `up.sh` stops waiting for DNS | The zone id in `~/.ucp-integrator/tofu.env` is wrong, or the zone is not active on Cloudflare yet |
| `up.sh` ends but the browser shows a certificate error | Let's Encrypt allows five certificates a week for the same names. This happens only if `caddy-data.tgz` was lost; wait, or restore the file from a backup of this machine |
| SSH is refused | Your address changed: `tools/infra/allow-my-ip.sh <merchant>` |
| A deploy fails at "Let this runner through the firewall" | The repository secret `DO_FIREWALL_TOKEN` is missing or expired |
| `status.sh` lists a Droplet under "DigitalOcean" that no merchant shows as on | A state lost track of it and it is still billed. `tools/infra/tofu.sh live <merchant> plan` shows what the state holds; delete the Droplet by hand if the state is empty |
| A script failed halfway through an up | Run `up.sh` again. A dump is restored once, and never over a database that already has tables. Not yet rehearsed on a real server |
