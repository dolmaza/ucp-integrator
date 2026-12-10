# ADR-0020: Infrastructure as code and on-demand merchants
Status: Accepted. Builds on ADR-0010 and ADR-0019. Plan and its sixteen decisions (D1 to D16):
[docs/plans/on-demand-infrastructure.md](../plans/on-demand-infrastructure.md).

## Context
ADR-0019 gave one hand-built VPS a compose bundle and a release pipeline. Two things were missing. The server
cost the same whether anyone used it or not, and nobody did between demos. And ADR-0010's rule of one deployment
per store meant every new merchant was a day of clicking: a server, a firewall, DNS, secrets, a GitHub environment.

## Decision
**A merchant is a file.** `infra/merchants/<name>.tfvars` (region, size, whether it runs the mock shop) is the whole
description of a merchant's infrastructure. OpenTofu builds from it; nothing is created in a console.

**Two stacks.** `infra/tofu/foundation` holds what is kept forever and costs next to nothing: the DigitalOcean
project, the deploy SSH key, and one R2 backups bucket per merchant file. `infra/tofu/live` is one module with one
state per merchant: a Droplet, its VPC and firewall, and its DNS records. Destroying a merchant's live state is the
"down". State is on Cloudflare R2, encrypted by OpenTofu with a passphrase.

**One Droplet per merchant, running the ADR-0019 bundle unchanged.** `deploy/vps/` stays a generic bundle that
also works on a server built by hand. The merchant's hostnames are `agents.<merchant>.<zone>` and
`admin.<merchant>.<zone>` in one zone on Cloudflare, DNS only: Caddy keeps terminating TLS with its own ACME
certificates, so ADR-0019's forwarded-header and signature rules hold as they are.

**Down parks, up restores.** `tools/infra/down.sh` stops Caddy and the api, lets the Worker empty the outbox and
its queue (ADR-0014), dumps the database to the merchant's bucket, copies Caddy's certificates, and only then
destroys. `up.sh` builds the Droplet, installs a released version, restores the certificates and the newest final
dump, and starts the stack. RabbitMQ and Redis are not parked: a drained broker holds nothing, and a down is refused
while messages sit in the `.parked` queue unless the operator says otherwise.

**A gate before every destroy.** Nothing is destroyed unless the operator's machine holds the vault master key and
JWT key the server runs with, the dump is on R2 and on the machine with the same checksum, `pg_restore --list`
reads it, and the certificates are copied. A failure starts the stack again. The operator types the merchant's
name before the destroy.

**Secrets stay with the operator.** Each merchant's `.env` and `secrets/` are generated once on the operator's
machine (`~/.ucp-integrator/merchants/<name>/`), copied to the Droplet at every up, and backed up in a password
manager. ADR-0019's rule stands: the vault master key is never stored with the dumps. Caddy's certificates hold
private keys, so they are parked with the secrets, not on R2. A separate secrets vault is a later step; the scripts
read secrets through one helper so that move touches one place.

**Up and down run from the operator's machine, releases from CI.** Building and destroying needs tokens that can
delete everything, and CI does not get them. Releases keep ADR-0019's path, once per merchant: each merchant has a
GitHub environment (`merchant-<name>`) with its own approval, the repository variable `LIVE_MERCHANTS` lists the
merchants that are on, and a release skips the rest. A merchant that was off gets the current release at its next
up. The deploy job opens the merchant's firewall to its runner for the length of the job with a token that can
only edit firewalls.

**The mock shop is a released image, for demos only.** A merchant with `mock_shop = true` runs it from an overlay
(`deploy/vps/compose.mock-shop.yml`) with only its payment and order pages public. The overlay lets connectors
reach private addresses, which a real merchant's deployment never allows.

**Retention.** Nightly dumps are deleted after 14 days by the bucket's lifecycle rule; the last three final dumps
are kept. `remove-merchant.sh` is the only thing that deletes a merchant's bucket.

## Consequences
- A merchant that is off costs nothing on DigitalOcean; its parked data sits within R2's free tier. A merchant
  that is on costs one Droplet (about $24 a month at the default size, billed by the hour).
- An up takes minutes, not seconds, and agents get no answer while a merchant is off. This suits demos and
  pilots; a merchant with real traffic simply stays on.
- The Droplet's address changes at every up. DNS has a 60 second TTL, and the scripts rewrite the address and host
  key that releases use.
- The operator's machine is a single point of knowledge: without its copy of the vault master key (or the password
  manager's), a parked database cannot be read. The gate exists because of this.
- One R2 token reads every merchant's bucket today. A bucket per merchant leaves room for a token per merchant.
- Adding a merchant is `new-merchant.sh`, a foundation apply and `up.sh`. Connecting the store stays in the admin
  console ([merchant onboarding](../runbooks/merchant-onboarding.md)).

## Alternatives rejected
- **One server for all merchants.** Cheaper, but it breaks ADR-0010's isolation (one store's vault, database and
  agent keys per deployment) and makes "off" all-or-nothing.
- **Managed database and broker.** They bill while idle, which is the cost this removes.
- **A block volume kept between ups.** It bills while detached and ties the merchant to a region; a dump on R2
  does neither.
- **Cloudflare proxying.** It would change the host and path agents sign over (ADR-0019, troubleshooting), and
  hide client addresses from the admin allow-list.
- **Up and down as workflows.** Convenient, but it puts destroy-capable tokens and every merchant's secrets into
  GitHub.
