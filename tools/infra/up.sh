#!/usr/bin/env bash
# Brings a merchant up: from nothing on DigitalOcean to its gateway answering on its two hostnames,
# with the database, secrets and certificates it had at the last down.
#
#   tools/infra/up.sh <merchant>                    the latest release, the newest final dump
#   tools/infra/up.sh <merchant> --version 1.2.0    another released version
#   tools/infra/up.sh <merchant> --dump <name>      another dump of the bucket's final/
#
# A merchant with no dump yet gets a fresh install; its first Admin's one-time password is in
# ~/.ucp-integrator/merchants/<merchant>/secrets/bootstrap-admin-password.
#
# Every step looks first, so after a failure the same command picks up where it stopped.
#
# Needs ~/.ucp-integrator/tofu.env and the merchant's folder (tools/infra/new-merchant.sh), the
# foundation stack applied, Docker running and the GitHub CLI signed in.
set -euo pipefail
# shellcheck source=tools/infra/lib.sh
source "$(dirname "$0")/lib.sh"

usage="usage: tools/infra/up.sh <merchant> [--version <x.y.z>] [--dump <name>]"
[ $# -ge 1 ] || fail "$usage"
name="$1"
shift
version='' dump_name=''
while [ $# -gt 0 ]; do
  case "$1" in
    --version) version="${2:?--version needs a released version, e.g. 1.2.0}" && shift 2 ;;
    --dump) dump_name="${2:?--dump needs the name of a dump in final/}" && shift 2 ;;
    *) fail "$usage" ;;
  esac
done

need tofu jq curl docker ssh ssh-keygen doctl gh git tar sha256sum
load_tofu_env
use_merchant "$name"
trap close_ssh EXIT

step "preflight"
env_file="$merchant_dir/.env"
[ -s "$env_file" ] || fail "$env_file is missing: tools/infra/new-merchant.sh $merchant <admin e-mail> makes it"
for secret in jwt-signing-key.pem vault-master-key bootstrap-admin-email bootstrap-admin-password; do
  [ -s "$merchant_dir/secrets/$secret" ] || fail "$merchant_dir/secrets/$secret is missing (restore the folder from the password manager)"
done
[ -e "$merchant_dir/secrets/vault-master-key-previous" ] || fail "$merchant_dir/secrets/vault-master-key-previous is missing (an empty file outside a key rotation)"
[ -n "$(env_value "$env_file" ADMIN_ALLOWED_IPS)" ] || fail "ADMIN_ALLOWED_IPS is empty in $env_file"
# The mock shop is switched on in two places that must agree: the tfvars file (its hostname) and
# the .env (its overlay and keys).
if [ "$(merchant_setting mock_shop false)" = true ]; then
  [ -n "$(env_value "$env_file" MOCK_SHOP_API_KEY)" ] && [ -n "$(env_value "$env_file" COMPOSE_FILE)" ] \
    || fail "$merchant has mock_shop = true but $env_file has no mock shop settings: run tools/infra/new-merchant.sh $merchant <admin e-mail> again"
elif [ -n "$(env_value "$env_file" COMPOSE_FILE)" ]; then
  fail "$env_file switches an overlay on (COMPOSE_FILE) but infra/merchants/$merchant.tfvars has mock_shop = false"
fi
[ -n "$TF_VAR_cloudflare_zone_id" ] || fail "CLOUDFLARE_ZONE_ID is empty in $tofu_env: the hostnames need the domain's zone"
[ "$(tofu_output foundation backup_buckets | jq -r --arg m "$merchant" '.[$m] // empty')" = "$backup_bucket" ] \
  || fail "no backups bucket for $merchant yet: tools/infra/tofu.sh foundation apply"

github_env_exists || fail "no GitHub environment $(github_env): run tools/infra/new-merchant.sh $merchant <admin e-mail> again"

git fetch -q --tags origin
if [ -z "$version" ]; then
  version="$(gh release view --json tagName -q .tagName 2> /dev/null || true)"
  version="${version#v}"
  [ -n "$version" ] || fail "the repository has no release yet: run the release workflow, or pass --version"
fi
git rev-parse -q --verify "refs/tags/v$version" > /dev/null || fail "v$version is not a release tag"
echo "version:  $version"

if [ -z "$dump_name" ]; then
  dump_name="$(final_dumps | tail -1)"
  # A merchant that was parked from this machine has a dump; an empty bucket then means the wrong
  # bucket or a deleted dump, and a fresh install would start it with an empty database.
  if [ -z "$dump_name" ] && { [ -s "$caddy_archive" ] || compgen -G "$park_dir/*.dump" > /dev/null; }; then
    fail "$merchant was parked before ($park_dir) but $backup_bucket/final/ has no dump; put one back, or move the local copies away for a fresh install"
  fi
fi
dump_sha=
if [ -n "$dump_name" ]; then
  dump_sha="$(r2 cat "r2:$backup_bucket/final/$dump_name.sha256" | cut -d' ' -f1)"
  [ -n "$dump_sha" ] || fail "no final/$dump_name.sha256 next to the dump"
  # The dump can only be read with the vault master key the server had when it was taken.
  dump_key_sha="$(r2 cat "r2:$backup_bucket/final/$dump_name.vault-key.sha256" | cut -d' ' -f1)"
  [ "$dump_key_sha" = "$(sha256sum "$merchant_dir/secrets/vault-master-key" | cut -d' ' -f1)" ] \
    || fail "$merchant_dir/secrets/vault-master-key is not the key final/$dump_name was taken with; restore the right one from the password manager"
  echo "dump:     final/$dump_name"
else
  echo "dump:     none in $backup_bucket/final/: a fresh install"
fi

step "DigitalOcean and DNS (live stack)"
plan_and_apply live ''
host="$(tofu_output live droplet_ip)"
ucp_domain="$(tofu_output live ucp_domain)"
admin_domain="$(tofu_output live admin_domain)"
# Empty for a merchant without the mock shop.
shop_domain="$(tofu_output live shop_domain)"
[ -n "$host" ] && [ -n "$ucp_domain" ] && [ -n "$admin_domain" ] || fail "the live stack has no Droplet or hostnames after the apply"
echo "Droplet $host: $ucp_domain, $admin_domain"
printf '%s\n' "$host" > "$host_file"

step "first boot"
# A new Droplet may reuse an address an old one had, under another host key.
if ! as_deploy "$host" true 2> /dev/null; then
  ssh-keygen -R "$host" > /dev/null 2>&1 || true
  for _ in $(seq 1 40); do
    ssh -o StrictHostKeyChecking=accept-new "${ssh_opts[@]}" -i "$admin_key" -o IdentitiesOnly=yes "ucp@$host" true 2> /dev/null && break
    sleep 6
  done
fi
as_owner "$host" 'cloud-init status --wait > /dev/null; cloud-init status'

step "DNS"
# Caddy asks Let's Encrypt for certificates as it starts, and that fails until the names resolve.
resolves() {
  curl -fsS -H 'accept: application/dns-json' "https://cloudflare-dns.com/dns-query?name=$1&type=A" \
    | jq -e --arg ip "$host" '[.Answer[]?.data] | index($ip)' > /dev/null
}
for domain in "$ucp_domain" "$admin_domain" $shop_domain; do
  for _ in $(seq 1 30); do resolves "$domain" && break; sleep 6; done
  resolves "$domain" || fail "$domain does not resolve to $host yet; run up.sh again in a minute"
  echo "$domain -> $host"
done

step "the bundle, settings and secrets"
# deploy/vps as the release has it, as the deploy workflow would copy it.
git archive --format=tar "v$version" deploy/vps | as_deploy "$host" "tar -xf - --strip-components=2 -C $remote_dir && chmod +x $remote_dir/*.sh"
# The merchant's .env with this up's hostnames and version.
tr -d '\r' < "$env_file" \
  | sed -e "s|^UCP_VERSION=.*|UCP_VERSION=$version|" -e "s|^UCP_DOMAIN=.*|UCP_DOMAIN=$ucp_domain|" \
    -e "s|^ADMIN_DOMAIN=.*|ADMIN_DOMAIN=$admin_domain|" -e "s|^SHOP_DOMAIN=.*|SHOP_DOMAIN=$shop_domain|" \
  | as_deploy "$host" "umask 077; cat > $remote_dir/.env"
# Secrets are files only the containers' app user (uid 1654) reads; the folder is deploy's.
tar -C "$merchant_dir" -cf - secrets | as_owner "$host" "
  set -e
  sudo rm -rf $remote_dir/secrets
  sudo tar -xf - -C $remote_dir --no-same-owner
  sudo chown deploy:deploy $remote_dir/secrets && sudo chmod 0700 $remote_dir/secrets
  sudo chown 1654:1654 $remote_dir/secrets/* && sudo chmod 0400 $remote_dir/secrets/*"
rclone_conf | as_deploy "$host" 'install -d -m 0700 ~/.config/rclone && umask 077 && cat > ~/.config/rclone/rclone.conf'
# Private images: a token that can only read packages (GHCR_USER and GHCR_READ_TOKEN in tofu.env).
ghcr_token="$(env_value "$tofu_env" GHCR_READ_TOKEN)"
if [ -n "$ghcr_token" ]; then
  printf '%s' "$ghcr_token" | as_deploy "$host" "docker login ghcr.io -u '$(require_value "$tofu_env" GHCR_USER)' --password-stdin" > /dev/null
  echo "signed in to ghcr.io"
fi

step "certificates"
if [ ! -s "$caddy_archive" ]; then
  echo "none parked: Caddy asks Let's Encrypt for new ones"
elif as_deploy "$host" 'docker volume inspect ucp-integrator_caddy_data > /dev/null 2>&1'; then
  echo "Caddy's volume is there already"
else
  # Labelled as compose would label it, so compose takes the volume as its own.
  as_deploy "$host" "
    set -e
    cd $remote_dir
    image=\"\$(docker compose config --images | grep -m1 '^caddy:')\"
    docker volume create --label com.docker.compose.project=ucp-integrator --label com.docker.compose.volume=caddy_data ucp-integrator_caddy_data > /dev/null
    docker run --rm -i -v ucp-integrator_caddy_data:/data \"\$image\" tar -xzf - -C /data" < "$caddy_archive"
  echo "restored from $caddy_archive"
fi

if [ -n "$dump_name" ]; then
  step "database"
  run_script "$host" deploy/vps/unpark.sh "$backup_bucket" "final/$dump_name" "$dump_sha"
fi

step "services"
# Pulls, starts, and probes both hostnames through Caddy. The api migrates the database forward.
as_deploy "$host" "$remote_dir/deploy.sh $version"

step "nightly backups"
as_deploy "$host" "(crontab -l 2> /dev/null | grep -v backup.sh || true; echo '15 2 * * * BACKUP_REMOTE=r2:$backup_bucket/nightly $remote_dir/backup.sh >> /var/backups/ucp-integrator/backup.log 2>&1') | crontab -"
echo "02:15 UTC to $backup_bucket/nightly/, kept 14 days"

step "GitHub: where releases deploy to"
gh variable set DEPLOY_HOST --env "$(github_env)" --body "$host" > /dev/null
gh variable set ADMIN_DOMAIN --env "$(github_env)" --body "$admin_domain" > /dev/null
# This Droplet's host key, as this machine accepted it at first boot.
ssh-keygen -F "$host" | grep -v '^#' | gh variable set DEPLOY_KNOWN_HOSTS --env "$(github_env)" > /dev/null
set_live add
echo "$(github_env) points at $host; releases deploy to: $(live_merchants)"

step "$merchant is up"
echo "Agents:   https://$ucp_domain/.well-known/ucp"
echo "Console:  https://$admin_domain (open to $(env_value "$env_file" ADMIN_ALLOWED_IPS))"
if [ -n "$shop_domain" ]; then
  echo "Mock shop: connector base URL http://mock-shop:8080; payment pages on https://$shop_domain."
  echo "          Its API key and webhook secret are MOCK_SHOP_* in $env_file; the shop starts empty of orders."
fi
if [ -n "$dump_name" ]; then
  echo "Database from final/$dump_name, on version $version."
else
  echo "A fresh install on version $version. Sign in as $(cat "$merchant_dir/secrets/bootstrap-admin-email") with the"
  echo "one-time password in $merchant_dir/secrets/bootstrap-admin-password."
fi
echo "Off again with: tools/infra/down.sh $merchant"
