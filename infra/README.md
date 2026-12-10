# Infrastructure as code

OpenTofu stacks and the scripts that run them, for merchants that are brought up and taken down on
demand. The design and its phases are in
[docs/plans/on-demand-infrastructure.md](../docs/plans/on-demand-infrastructure.md).

| Path | What it is |
|---|---|
| `infra/tofu/foundation/` | Kept forever: one R2 backups bucket per merchant, the DigitalOcean project, the deploy key |
| `infra/merchants/<name>.tfvars` | One file per merchant; the file's name is the merchant's name |
| `infra/tofu/live/` | One merchant while it is on, destroyed on a down: VPC, firewall, Droplet, DNS records. One state per merchant |
| `tools/infra/new-merchant.sh` | Adds a merchant: its tfvars file, and its secrets and settings on this machine |
| `tools/infra/up.sh`, `down.sh` | Bring a merchant up with its parked data; park it and destroy what is billed |
| `tools/infra/status.sh` | Every merchant: on or off, cost, what is parked |
| `tools/infra/allow-my-ip.sh` | Reopens SSH to a live merchant after your address changed |
| `tools/infra/remove-merchant.sh` | Removes a merchant that is off, for good |
| `tools/infra/tofu.sh` | Runs OpenTofu on a stack with the secrets loaded and the state on R2 |
| `tools/infra/lib.sh` | Shared helpers, sourced by the scripts |
| `tools/infra/tofu.env.example` | Template for `~/.ucp-integrator/tofu.env` |
| `deploy/vps/park.sh`, `unpark.sh` | Run on the Droplet by `down.sh` and `up.sh`: dump the database to R2; restore it |

## One-time setup

These are the only things made by hand. Run the commands in Git Bash from the repository.

1. **Tools:** OpenTofu 1.10, `doctl`, `gh`, `jq`, Docker Desktop, `ssh-keygen`.
2. **Cloudflare R2:** turn R2 on (default jurisdiction) and create the bucket `ucp-integrator-tfstate`.
3. **State token:** R2 → Manage API tokens → Object Read & Write, limited to `ucp-integrator-tfstate`.
4. **Cloudflare API token:** a custom token with Account → Workers R2 Storage → Edit. Add Zone → DNS →
   Edit and Zone → Zone → Read once the domain is on Cloudflare.
5. **DigitalOcean token:** API → Tokens, full access. Your own SSH public key must already be in the
   account (Settings → Security → SSH keys).
6. **Deploy key**, used by releases to reach every Droplet:
   ```bash
   ssh-keygen -t ed25519 -N '' -C ucp-integrator-deploy -f ~/.ssh/ucp-integrator-deploy
   ```
7. **State passphrase:** `openssl rand -base64 32`, kept in the password manager.
8. **The env file:**
   ```bash
   mkdir -p ~/.ucp-integrator && cp tools/infra/tofu.env.example ~/.ucp-integrator/tofu.env
   ```
   Fill it in as its comments say, and keep a copy in the password manager.

## Foundation

```bash
tools/infra/tofu.sh foundation plan
tools/infra/tofu.sh foundation apply
```

Apply it again after adding a file to `infra/merchants/`: that makes the merchant's backups bucket.
Then create the backups token (step in `tofu.env.example`) and put its keys in `tofu.env`.

The state is encrypted with the passphrase before it leaves the machine. Lose the passphrase and
the state cannot be read; the resources would have to be imported again.

## Merchants

A merchant needs the domain's zone on Cloudflare (`CLOUDFLARE_ZONE_ID`), the backups token
(`BACKUP_R2_*`) and at least one release of the repository: `up.sh` installs a released version.

```bash
tools/infra/new-merchant.sh demo you@example.com --mock-shop   # once; then commit the tfvars file
tools/infra/tofu.sh foundation apply                           # the merchant's backups bucket
tools/infra/up.sh demo                                         # about 10 minutes
tools/infra/down.sh demo --dry-run                             # rehearse a down; stops nothing
tools/infra/down.sh demo                                       # park and destroy; $0 on DigitalOcean
tools/infra/status.sh
tools/infra/remove-merchant.sh demo                             # for good: dumps, bucket, state, environment
```

The operator's runbook, with what to do when a step fails, is
[docs/runbooks/on-demand-merchants.md](../docs/runbooks/on-demand-merchants.md); the decisions are in
[ADR-0020](../docs/adr/0020-on-demand-merchant-infrastructure.md).

Its hostnames are `agents.<merchant>.<zone>` and `admin.<merchant>.<zone>`.

A merchant made with `--mock-shop` also runs the mock shop (`deploy/vps/compose.mock-shop.yml`): a store
for the demo's connector, reachable by the gateway at `http://mock-shop:8080`, with its payment and order
pages on `shop.<merchant>.<zone>`. Its API key and webhook secret are generated per merchant
(`MOCK_SHOP_*` in the merchant's `.env`). It keeps its data in memory, so it is empty after every up. The
overlay lets connectors call private addresses, so it is never for a real merchant.

What survives a down, and where:

| What | Where |
|---|---|
| The database | `ucp-integrator-backups-<merchant>/final/` on R2 (the last three), and a copy in `~/ucp-integrator-park/<merchant>/` |
| `secrets/` and `.env` | `~/.ucp-integrator/merchants/<merchant>/` only, with your copy in the password manager. The vault master key is never on R2 |
| Caddy's certificates | `~/.ucp-integrator/merchants/<merchant>/caddy-data.tgz`. They hold private keys, so they stay with the secrets |
| RabbitMQ, Redis | Nothing: `down.sh` lets the Worker empty the outbox and its queue before the dump |

`down.sh` refuses to destroy anything unless this machine holds the vault master key and JWT key the
server runs with, the dump is on R2 and readable, and the certificates are copied. `up.sh` refuses a
dump that was taken with another vault master key.

### Releases

A release deploys to every merchant that is on and skips the rest; a merchant that was off gets the
current release at its next up. `new-merchant.sh` creates the merchant's GitHub environment
(`merchant-<name>`, you as required reviewer). `up.sh` writes the Droplet's address and host key
to it and adds the merchant to the repository variable `LIVE_MERCHANTS`; `down.sh` takes it off
that list before it stops anything, and refuses to start while a release, rollback or deploy is
running.

Two repository secrets are set by hand, once ([PIPELINE.md](../docs/cicd/PIPELINE.md#secrets-and-variables)):
`DEPLOY_SSH_KEY` (the deploy key's private half) and `DO_FIREWALL_TOKEN` (a DigitalOcean token that
may only read and update firewalls; the deploy job opens SSH to its runner and closes it again).
