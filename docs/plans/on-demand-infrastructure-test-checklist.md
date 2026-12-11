# Test checklist: on-demand merchants

What has to be run to prove the work of [on-demand-infrastructure.md](on-demand-infrastructure.md) (ADR-0020).
None of the steps below has been run against real accounts yet: the scripts were linted and their database
park and restore was tested locally, nothing more. Expect the first real run to find defects; when a step
fails, keep the script's output.

Run everything in Git Bash from the repository's root, on `main`. Tick a box only when you saw the expected
result yourself. The whole checklist costs well under a dollar on DigitalOcean (a Droplet is about $0.04 an hour).

## 0. Before you start

- [ ] The one-time setup in [infra/README.md](../../infra/README.md#one-time-setup) is done: tools installed, the
      bucket `ucp-integrator-tfstate`, the state token, the Cloudflare API token, the DigitalOcean token, the deploy
      key, the passphrase, and `~/.ucp-integrator/tofu.env` filled in.
- [ ] The domain is bought, its zone is **active** on Cloudflare, `CLOUDFLARE_ZONE_ID` is in `tofu.env`, and the
      Cloudflare API token has Zone → DNS → Edit and Zone → Zone → Read for it.
- [ ] `doctl account get` and `gh auth status` both answer, and Docker Desktop is running.
- [ ] Repository secrets are set: `gh secret list` shows `DEPLOY_SSH_KEY` and `DO_FIREWALL_TOKEN`.
- [ ] A release exists: Actions → **release** → Run workflow on `main` with bump `major`. Expected: tag `v1.0.0`, a
      GitHub Release, and four images on GHCR (api, worker, ui, mock-shop). The `deploy` job is skipped, because no
      merchant is on.
- [ ] The four GHCR packages are public, or `GHCR_USER` and `GHCR_READ_TOKEN` are in `tofu.env`.

## 1. Foundation

```bash
tools/infra/tofu.sh foundation plan
tools/infra/tofu.sh foundation apply
tools/infra/tofu.sh foundation plan
```

- [ ] The first plan creates only: the DigitalOcean project `ucp-integrator`, the SSH key `ucp-integrator-deploy`,
      the bucket `ucp-integrator-backups-demo` and its lifecycle rule. Nothing is changed or destroyed.
- [ ] After the apply, the second plan says **No changes**.
- [ ] The state is encrypted: the object `foundation/terraform.tfstate` in `ucp-integrator-tfstate` (Cloudflare
      dashboard) is not readable JSON with resource names in it.
- [ ] Create the backups token (R2 → Manage API tokens, Object Read & Write, the `ucp-integrator-backups-*`
      buckets) and put its two keys in `tofu.env`.

## 2. The demo merchant's files

```bash
tools/infra/new-merchant.sh demo <your e-mail> --mock-shop
tools/infra/new-merchant.sh demo <your e-mail> --mock-shop
```

- [ ] The first run creates `~/.ucp-integrator/merchants/demo/` with `.env` and five files in `secrets/`, adds the
      mock shop's settings, and creates the GitHub environment `merchant-demo` (Settings → Environments) with you as
      required reviewer.
- [ ] The second run changes nothing: only `keep` lines.
- [ ] `git status` is clean (`infra/merchants/demo.tfvars` is already committed).
- [ ] **Copy `~/.ucp-integrator/merchants/demo/` to the password manager now.**

## 3. First up

```bash
time tools/infra/up.sh demo
tools/infra/status.sh
```

Write the time down: ______ minutes.

- [ ] The plan `up.sh` shows creates a Droplet `ucp-demo`, a VPC, a firewall and three DNS records, and destroys
      nothing.
- [ ] The script ends with "demo is up" and prints the agents', console's and mock shop's addresses.
- [ ] `https://agents.demo.<zone>/.well-known/ucp` answers with JSON, and the browser shows a valid certificate.
- [ ] `https://agents.demo.<zone>/admin` answers 404.
- [ ] `https://admin.demo.<zone>` shows the sign-in page from your address. From another network (a phone on
      mobile data) it is refused.
- [ ] `https://shop.demo.<zone>/api/v1/products` answers 404 (the shop's API is not public).
- [ ] Sign in with your e-mail and the password in `secrets/bootstrap-admin-password`; the console makes you
      replace it. Put the new password in the password manager.
- [ ] `status.sh` shows demo **on** with its address, size and monthly price, and "Releases deploy to: ["demo"]".
- [ ] `gh variable list --env merchant-demo` shows `DEPLOY_HOST`, `DEPLOY_KNOWN_HOSTS` and `ADMIN_DOMAIN`.
- [ ] In DigitalOcean the Droplet is in the project `ucp-integrator`, and its firewall allows port 22 from your
      address only.

## 4. Connect the mock shop and take an order

Follow [merchant-onboarding.md](../runbooks/merchant-onboarding.md) in the console.

- [ ] Connector: the "Mock shop (Generic REST)" template, base URL `http://mock-shop:8080`, API key
      `MOCK_SHOP_API_KEY` from the merchant's `.env`.
- [ ] Security → Secrets: `platform-webhook-secret` holds `MOCK_SHOP_WEBHOOK_SECRET` from the same file.
- [ ] **Test all operations** passes, and the connector is published. This is phase 4's own done-criterion.
- [ ] One order goes through to the end, including the payment page on `https://shop.demo.<zone>/pay/<id>`
      ("Approve payment"), and shows as paid in the console. This also proves the shop's webhook reaches the gateway.
- [ ] Note the order's number: ________. You look for it again after the down and up.

## 5. While it is on

```bash
tools/infra/allow-my-ip.sh demo
ssh -i ~/.ssh/ucp-integrator-deploy deploy@<address> 'crontab -l'
ssh -i ~/.ssh/ucp-integrator-deploy deploy@<address> 'BACKUP_REMOTE=r2:ucp-integrator-backups-demo/nightly /opt/ucp-integrator/backup.sh'
```

- [ ] `allow-my-ip.sh` plans a change to the firewall only (or none) and SSH still works.
- [ ] The crontab has one `backup.sh` line at 02:15.
- [ ] The backup run ends without an error and a dump appears under `nightly/` in the bucket.

## 6. A release to a merchant that is on

Merge any small change, then Actions → **release** → Run workflow (bump `auto`).

- [ ] The `deploy` job shows one entry, `demo`, and waits for your approval of `merchant-demo`.
- [ ] After approval it ends green: the firewall step opens port 22 to the runner, the deploy runs, and the
      "Close the firewall again" step runs.
- [ ] Afterwards the firewall in DigitalOcean has no rule for the runner's address.
- [ ] The console (or `docker compose ps` on the server) shows the new version.

Then a rollback: Actions → **rollback** → the previous version, merchant `demo`, `schema_checked` ticked.

- [ ] It deploys the previous version to demo after approval.
- [ ] Run **rollback** once with a merchant name that is not on (for example `nobody`): the deploy job is skipped,
      nothing asks for approval.

## 7. Down

```bash
tools/infra/down.sh demo --dry-run
time tools/infra/down.sh demo
tools/infra/status.sh
```

Write the time down: ______ minutes.

- [ ] The dry run ends with "dry run passed", the site still answers during and after it, and the bucket has no
      `dry-run/` objects left.
- [ ] The real run asks for `down`, prints "quiesced: outbox 0, queue 0, retry 0, parked 0", passes the gate (dump on
      R2 and locally with the same sha256, `pg_restore --list` reads it, certificates copied), then lists what is
      destroyed and asks for the merchant's name.
- [ ] It ends with "demo is off".
- [ ] `status.sh` shows demo **off**, one final dump, the certificates' archive, "DigitalOcean: nothing", and
      "Releases deploy to: []".
- [ ] In DigitalOcean: no Droplet, firewall or VPC named `ucp-demo`. In Cloudflare: the three DNS records are gone.
- [ ] On this machine: a dump in `~/ucp-integrator-park/demo/` and
      `~/.ucp-integrator/merchants/demo/caddy-data.tgz`.
- [ ] In the bucket: `final/<stamp>.dump`, its `.sha256` and its `.vault-key.sha256`.

## 8. While it is off

- [ ] `tools/infra/down.sh demo` says the merchant is off already and changes nothing.
- [ ] Cut a release (Actions → **release**). The images are published and the `deploy` job is skipped; nothing asks
      for approval.

## 9. Up again

```bash
time tools/infra/up.sh demo
```

Write the time down: ______ minutes.

- [ ] The script restores Caddy's certificates from the archive and the database from the final dump.
- [ ] The Droplet has a new address, and both hostnames answer with a valid certificate. The certificate's
      "issued on" date is the one from step 3, not today (it was restored, not issued again).
- [ ] It runs the release cut in step 8, although that release was never deployed to it.
- [ ] You sign in with the password you set in step 3, not the bootstrap one.
- [ ] The connector is still published and the order from step 4 is there.
- [ ] A new order goes through to the end. The mock shop itself starts empty: its old orders are gone, by design.
- [ ] `status.sh` shows demo on, and "Releases deploy to: ["demo"]".
- [ ] `gh variable get DEPLOY_HOST --env merchant-demo` shows the new address.

Then run step 7 and step 9 once more, to see the second cycle behave like the first (it keeps at most three
final dumps).

## 10. The refusals

Safe to try; each must stop without changing anything.

- [ ] `tools/infra/up.sh demo --version 9.9.9` : no such release.
- [ ] `tools/infra/up.sh demo --dump nothing.dump` (with demo off): no such dump.
- [ ] `tools/infra/remove-merchant.sh demo` (with demo on): told to run `down.sh` first.
- [ ] `tools/infra/down.sh demo` while a release workflow is running: told to wait.
- [ ] `tools/infra/new-merchant.sh Bad_Name a@b.c`: not a merchant name.

## 11. A second merchant, then remove it

Proves that adding a merchant is three commands, and tests the removal on a merchant nobody needs.

```bash
tools/infra/new-merchant.sh zz-test <your e-mail>
tools/infra/tofu.sh foundation apply
tools/infra/up.sh zz-test
tools/infra/status.sh
tools/infra/down.sh zz-test
tools/infra/remove-merchant.sh zz-test --delete-local
tools/infra/tofu.sh foundation plan
```

- [ ] The foundation apply creates only `ucp-integrator-backups-zz-test` and its lifecycle rule.
- [ ] `zz-test` comes up on `agents.zz-test.<zone>` beside demo, without the mock shop (`shop.zz-test.<zone>` does
      not resolve), and demo is untouched.
- [ ] `status.sh` lists both merchants and adds their prices.
- [ ] `remove-merchant.sh` lists what it deletes and asks for the name. Afterwards: the bucket is gone, the
      environment `merchant-zz-test` is gone, `infra/merchants/zz-test.tfvars` is gone from the working tree, and
      `~/.ucp-integrator/merchants/zz-test` and `~/ucp-integrator-park/zz-test` are gone.
- [ ] The last foundation plan says **No changes**, and demo's bucket is still there.
- [ ] Do not commit `zz-test.tfvars` at any point; `git status` is clean at the end.

## 12. Finish

- [ ] Take demo down if nobody needs it: `tools/infra/down.sh demo`.
- [ ] The DigitalOcean billing page shows only what `status.sh` lists, apart from the hand-built server.
- [ ] Record the three timings and the month's cost in the plan (phase 6).
- [ ] Retire the hand-built Droplet and its firewall. Confirm first that nothing on it is needed; this is deleted
      by hand and cannot be undone.
- [ ] No document names the hand-built server as current.

## Not covered by this checklist

- A restore after losing the operator's machine (from the password manager's copy of the merchant's folder).
- A down with messages in the `.parked` queue (`--allow-parked`), and a down that times out waiting for the outbox.
- A release that adds a migration, deployed to a merchant restored from an older dump.
- Two merchants deploying in the same release when one of them fails.
