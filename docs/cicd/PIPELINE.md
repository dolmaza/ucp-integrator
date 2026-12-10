# CI/CD pipeline

Rule zero: **a deployment happens only because a version was cut.** Pull requests and pushes to `main` run CI;
nothing else ever reaches a merchant (ADR-0019). A merchant that is off is skipped and gets the version at its
next `up.sh`.

```
 pull request / push to main          Actions → release (on main, by hand)               production
 ───────────────────────────          ─────────────────────────────────────              ──────────
 ci.yml                               release.yml                                         deploy.yml
  backend · mock-shop · frontend       version   next semver from commits, notes,          (environment: merchant-<name>,
  conformance · woocommerce(-plugin)             requires green ci on the commit            required reviewers)
  security (gitleaks, NuGet, npm)      images    build → Trivy → SBOM → push (×3)          copy compose + scripts
  images (build + Trivy)               publish   tag vX.Y.Z, GitHub Release + assets  ───►  deploy.sh X.Y.Z over SSH
                                       deploy    deploy.yml per live merchant               health through Caddy
                                                                                           notify
                                      rollback.yml (version) ── migration check ──────────► deploy.yml
```

## Workflows

| File | Trigger | Does |
|---|---|---|
| `ci.yml` | pull request, push to `main` | every gate in [CONTRIBUTING](../CONTRIBUTING.md#gates-ci-runs-all-of-them-on-every-pr), the UCP conformance suite against the mock shop and WooCommerce, a secret scan, dependency audits, and an image build with a Trivy scan |
| `release.yml` | **Run workflow** on `main`, bump `auto` / `patch` / `minor` / `major` | computes the version, builds the api, worker, ui and mock-shop images once (the mock shop runs only beside a demo merchant), fails on fixable HIGH/CRITICAL vulnerabilities, writes an SPDX SBOM per image, pushes to GHCR, creates the tag and GitHub Release, then deploys |
| `deploy.yml` | called by release (once per merchant that is on) and rollback, or run by hand with a version and a merchant | skips a merchant that is off; checks the images exist, lets the runner through the merchant's firewall for the job, copies that tag's `deploy/vps` files to the server, runs `deploy.sh`, posts the result |
| `rollback.yml` | **Run workflow** with an earlier version and a merchant | refuses without the schema confirmation, lists migrations added since that version, then runs `deploy.yml` |

## Versioning

[Semantic versioning](https://semver.org) from [Conventional Commits](https://www.conventionalcommits.org) since
the last `vX.Y.Z` tag (`.github/scripts/next-version.sh`):

| Commits since the last tag | Next version |
|---|---|
| `type!:` or a `BREAKING CHANGE:` footer | major |
| any `feat:` | minor |
| `fix:` / `perf:` only | patch |
| nothing releasable (`docs:`, `chore:`, …) | the release stops |

`auto` reads the commits; the other choices force a bump (e.g. `major` for the first 1.0.0). The notes in the
GitHub Release list breaking changes, features, fixes and performance work by scope.

Each release produces, all traceable to one commit:

- `ghcr.io/<owner>/ucp-integrator-{api,worker,ui}:X.Y.Z` and `:sha-<commit>`, labelled with the OCI
  `source`, `version` and `revision`;
- `ucp-integrator-{api,worker,ui}-X.Y.Z.spdx.json` (SBOMs) and `ucp-integrator-vps-X.Y.Z.tar.gz` (the server
  files) on the GitHub Release.

The admin UI image is built with an empty `VITE_API_URL`, so it calls its own origin and serves any domain.

## Gates

| Gate | Where | Fails on |
|---|---|---|
| Build, tests, lint, format, E2E, conformance | `ci.yml` | any failure (see CONTRIBUTING) |
| Secret scan | `ci.yml` → `security` | a secret in the commits being added (gitleaks) |
| Dependencies | `ci.yml` → `security` | a vulnerable NuGet package (any severity), a HIGH/CRITICAL npm advisory in the UI's runtime dependencies |
| Images | `ci.yml` → `images`, `release.yml` → `images` | a HIGH or CRITICAL vulnerability that has a fix (Trivy, `ignore-unfixed`) |
| Release on a green commit | `release.yml` → `version` | `ci.yml` has not succeeded on the commit being released |
| Merchant approval | `deploy.yml` | a required reviewer of the merchant's environment has not approved |

The UI's development tooling is audited by hand rather than gated: it runs only on developer machines and in CI,
never in an image (`npm audit` without `--omit=dev`).

## Deployment strategy

One server, so **recreate with a health gate**: `docker compose pull && up -d --wait`, then the readiness probe and
the UCP profile are fetched through Caddy. Expect a few seconds of downtime per release. Previous images stay in
GHCR, so a rollback is the same deploy with an older version. Database migrations only go forward; a rollback
across a migration needs a restore (runbook, "Roll back").

## Secrets and variables

Values are never in the repository. Each merchant has an environment, `merchant-<name>`; the scripts in
`tools/infra/` keep its variables, so only the three secrets are set by hand, once.

| Name | Kind | Scope | Purpose | How to provision |
|---|---|---|---|---|
| `LIVE_MERCHANTS` | variable | repository | JSON list of the merchants that are on; `release.yml` deploys to these | kept by `tools/infra/up.sh` and `down.sh` |
| `DEPLOY_HOST` | variable | merchant-`<name>` | the merchant's Droplet address | written by `up.sh` at every up |
| `DEPLOY_KNOWN_HOSTS` | variable | merchant-`<name>` | that Droplet's host key (public), so the runner never trusts on first use | written by `up.sh` at every up |
| `ADMIN_DOMAIN` | variable | merchant-`<name>` | shown as the environment URL | written by `up.sh` |
| `DEPLOY_SSH_KEY` | secret | repository | private half of the deploy key (`~/.ssh/ucp-integrator-deploy`, [infra/README.md](../../infra/README.md)); every Droplet carries the public half | `gh secret set DEPLOY_SSH_KEY < ~/.ssh/ucp-integrator-deploy` |
| `DO_FIREWALL_TOKEN` | secret | repository | DigitalOcean token that opens SSH to the runner for one deploy; custom scopes, firewall read and update only | create it in DigitalOcean, then `gh secret set DO_FIREWALL_TOKEN` |
| `SLACK_WEBHOOK_URL` | secret | repository, optional | deploy results to a channel | `gh secret set SLACK_WEBHOOK_URL` |

`GITHUB_TOKEN` pushes the images (`packages: write`, release job only) and creates the release. Application
secrets (JWT key, vault master key, service passwords) are generated on the server by `deploy/vps/init.sh` and never
pass through GitHub.

### One-time GitHub setup

```bash
# Each merchant's environment (merchant-<name>) is created by tools/infra/new-merchant.sh, with you as its
# required reviewer where the repository's plan offers that.

# main: pull requests only, CI green
gh api -X PUT repos/{owner}/{repo}/branches/main/protection --input - <<'JSON'
{ "required_status_checks": { "strict": true, "contexts": ["backend", "mock-shop", "frontend", "conformance",
    "woocommerce-plugin", "woocommerce", "security"] },
  "enforce_admins": false, "required_pull_request_reviews": { "required_approving_review_count": 1 },
  "restrictions": null, "allow_force_pushes": false, "allow_deletions": false }
JSON
```

## Operate it

| Task | How |
|---|---|
| Cut a release | Actions → **release** → Run workflow on `main` (bump `auto`); approve each merchant's deployment when asked |
| First release | bump `major` → `1.0.0` |
| Read a failure | the job summary; `images` prints the Trivy table; `deploy` prints the api/worker logs from the server |
| Vulnerable base image | rebuild picks up OS fixes (`apk upgrade` in the UI image); bump the base tag in the Dockerfile if the fix is in a newer base |
| Roll back | Actions → **rollback** → the earlier version and the merchant; read the migration list it prints first ([runbook](../runbooks/deploy-vps.md#5-roll-back)) |
| Rotate the deploy key | new key pair at `~/.ssh/ucp-integrator-deploy`, `gh secret set DEPLOY_SSH_KEY`, apply the foundation; each merchant gets the new public half at its next up |
| Server operations | [docs/runbooks/deploy-vps.md](../runbooks/deploy-vps.md) |
