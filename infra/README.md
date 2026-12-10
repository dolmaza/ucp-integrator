# Infrastructure as code

OpenTofu stacks and the scripts that run them, for merchants that are brought up and taken down on
demand. The design and its phases are in
[docs/plans/on-demand-infrastructure.md](../docs/plans/on-demand-infrastructure.md).

| Path | What it is |
|---|---|
| `infra/tofu/foundation/` | Kept forever: one R2 backups bucket per merchant, the DigitalOcean project, the deploy key |
| `infra/merchants/<name>.tfvars` | One file per merchant; the file's name is the merchant's name |
| `tools/infra/tofu.sh` | Runs OpenTofu on a stack with the secrets loaded and the state on R2 |
| `tools/infra/lib.sh` | Shared helpers, sourced by the scripts |
| `tools/infra/tofu.env.example` | Template for `~/.ucp-integrator/tofu.env` |

The per-merchant `live` stack and `up.sh`, `down.sh` and `status.sh` arrive in phase 3.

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
