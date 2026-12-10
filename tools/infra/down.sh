#!/usr/bin/env bash
# Takes a merchant down: parks its data and destroys everything it has on DigitalOcean, so nothing
# is billed there.
#
#   tools/infra/down.sh <merchant>                 the real down
#   tools/infra/down.sh <merchant> --dry-run       every step except stopping the stack and the
#                                                  destroy: a dump under dry-run/ on R2, checked by
#                                                  the same gate, then deleted again
#   tools/infra/down.sh <merchant> --allow-parked  go on although messages sit in the .parked queue
#
# The gate: this machine's secrets are the ones the server runs with; the final dump is on R2 and
# on this machine with the same sha256 and pg_restore --list reads it; Caddy's certificates are
# copied here. Any failure stops the run with nothing destroyed and the stack started again.
# Before the destroy the operator types the merchant's name.
set -euo pipefail
# shellcheck source=tools/infra/lib.sh
source "$(dirname "$0")/lib.sh"

usage="usage: tools/infra/down.sh <merchant> [--dry-run] [--allow-parked]"
[ $# -ge 1 ] || fail "$usage"
name="$1"
shift
dry_run=false allow_parked=
while [ $# -gt 0 ]; do
  case "$1" in
    --dry-run) dry_run=true ;;
    --allow-parked) allow_parked=1 ;;
    *) fail "$usage" ;;
  esac
  shift
done

need tofu jq curl docker ssh doctl gh tar sha256sum
load_tofu_env
use_merchant "$name"
trap close_ssh EXIT

step "preflight"
host="$(tofu_output live droplet_ip)"
[ -n "$host" ] || fail "$merchant is off already: no live Droplet"
echo "$merchant: $host"
$dry_run || no_running_deploys
open_ssh "$host"
# What is destroyed with the server must exist here: the dump is unreadable without the vault key,
# and a new JWT key would sign every admin out.
for secret in vault-master-key jwt-signing-key.pem; do
  [ -s "$merchant_dir/secrets/$secret" ] || fail "$merchant_dir/secrets/$secret is missing on this machine"
  [ "$(as_owner "$host" "sudo sha256sum $remote_dir/secrets/$secret" | cut -d' ' -f1)" = "$(sha256sum "$merchant_dir/secrets/$secret" | cut -d' ' -f1)" ] \
    || fail "secrets/$secret on the server is not the one in $merchant_dir: copy the server's here (and to the password manager) first"
done
echo "this machine holds the server's vault master key and JWT key"

prefix=
$dry_run && prefix=dry-run/
stamp="$(date -u +%Y%m%dT%H%M%SZ)"

restart() {
  step "starting $merchant again"
  as_deploy "$host" "cd $remote_dir && docker compose up -d --wait" || true
  set_live add || true
  echo "Nothing was destroyed."
}

park_args=("$backup_bucket" "$prefix" "$stamp")
if ! $dry_run; then
  confirm_word down "This stops $merchant on $host: agents and the console get no answer."
  park_args+=(--stop)
  # No release starts a deploy to a server that is going away.
  set_live remove
  # From here on a failure leaves the stack stopped; start it rather than leave it so.
  # shellcheck disable=SC2154 # status is set inside the trap
  trap 'status=$?; [ $status = 0 ] || restart; close_ssh' EXIT
fi

step "parking the database on R2 ($backup_bucket/${prefix}final/)"
remote_env="UCP_ALLOW_PARKED=$allow_parked"
park_log="$(run_script "$host" deploy/vps/park.sh "${park_args[@]}" | tee /dev/stderr)"
remote_env=
read -r _ dump_key dump_sha _ <<< "$(grep '^DUMP ' <<< "$park_log")"
[ -n "${dump_sha:-}" ] || fail "park.sh reported no dump"
# Which key reads this dump; up.sh checks it before it builds anything.
sha256sum "$merchant_dir/secrets/vault-master-key" | cut -d' ' -f1 | r2 rcat "r2:$backup_bucket/$dump_key.vault-key.sha256"

step "the gate"
dump_name="${dump_key##*/}"
local_name="${prefix%/}${prefix:+-}$dump_name"
r2 copyto "r2:$backup_bucket/$dump_key" "/park/$local_name" --checksum
[ "$(sha256sum "$park_dir/$local_name" | cut -d' ' -f1)" = "$dump_sha" ] || fail "the local copy of $dump_key doesn't match its sha256"
echo "dump: on R2 and in $park_dir/$local_name, sha256 $dump_sha"
docker run --rm -v "$(winpath "$park_dir"):/db:ro" --entrypoint pg_restore "$postgres_image" --list "/db/$local_name" > /dev/null \
  || fail "pg_restore can't read $park_dir/$local_name"
echo "dump: pg_restore --list reads it"
# Caddy's certificates and ACME account: Let's Encrypt gives the same names 5 certificates a week,
# so every up reuses these.
as_deploy "$host" "
  set -e
  cd $remote_dir
  image=\"\$(docker compose config --images | grep -m1 '^caddy:')\"
  docker run --rm -v ucp-integrator_caddy_data:/data:ro \"\$image\" tar -czf - -C /data ." > "$caddy_archive.partial"
tar -tzf "$caddy_archive.partial" > /dev/null || fail "the archive of Caddy's data can't be read"
if $dry_run; then
  rm -f "$caddy_archive.partial"
  echo "certificates: archive reads (not kept in a dry run)"
else
  mv "$caddy_archive.partial" "$caddy_archive"
  echo "certificates: $caddy_archive"
fi

if $dry_run; then
  step "dry run passed"
  # delete, not purge: purge first asks for the bucket's versioning, which the backup token can't read.
  r2 delete "r2:$backup_bucket/dry-run/"
  echo "$merchant on $host was parked as a test and the gate passed. The dry-run objects on R2 are"
  echo "deleted; the local copy of the dump stays in $park_dir/$local_name. Nothing was stopped."
  exit 0
fi

step "destroy"
tofu_in live plan -destroy -input=false -no-color | grep -E '^\s+# |^Plan:' || true
read -r -p "Everything above is deleted from DigitalOcean and Cloudflare DNS. Type $merchant to go on: " answer
[ "$answer" = "$merchant" ] || fail "stopped before the destroy"
# Past this point there is nothing to start again.
trap - EXIT
close_ssh
tofu_in live destroy -input=false -auto-approve > /dev/null
ssh-keygen -R "$host" > /dev/null 2>&1 || true
rm -f "$host_file"
echo "destroyed"

step "old final dumps"
# The last three stay; a dump goes with its two sidecar files.
final_dumps | head -n -3 | while read -r old; do
  [ -n "$old" ] || continue
  for suffix in "" .sha256 .vault-key.sha256; do r2 deletefile "r2:$backup_bucket/final/$old$suffix" < /dev/null || true; done
  echo "deleted final/$old"
done

step "$merchant is off"
echo "Final dump:    $backup_bucket/$dump_key (and $park_dir/$local_name)"
echo "Certificates:  $caddy_archive"
echo "Back on with:  tools/infra/up.sh $merchant"
