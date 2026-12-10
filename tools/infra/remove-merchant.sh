#!/usr/bin/env bash
# Removes a merchant for good: its dumps on R2, its backups bucket, its OpenTofu state, its GitHub
# environment and its file in infra/merchants/. There is no way back from this; a down
# (tools/infra/down.sh) is the move that can be undone.
#
#   tools/infra/remove-merchant.sh <merchant>                  everything except this machine's copies
#   tools/infra/remove-merchant.sh <merchant> --delete-local   also the secrets, certificates and
#                                                              dumps this machine holds
#
# The merchant must be off. Without --delete-local this machine keeps the last dumps and the vault
# master key that reads them (~/ucp-integrator-park/<merchant>, ~/.ucp-integrator/merchants/<merchant>),
# so the data can still be restored by hand; delete the two folders when it never will be.
# Afterwards, commit the removal of infra/merchants/<merchant>.tfvars.
set -euo pipefail
# shellcheck source=tools/infra/lib.sh
source "$(dirname "$0")/lib.sh"

usage="usage: tools/infra/remove-merchant.sh <merchant> [--delete-local]"
[ $# -ge 1 ] || fail "$usage"
name="$1"
shift
delete_local=false
while [ $# -gt 0 ]; do
  case "$1" in
    --delete-local) delete_local=true ;;
    *) fail "$usage" ;;
  esac
  shift
done

need tofu jq curl docker doctl gh
load_tofu_env
use_merchant "$name"
# A read of the live state needs no real address for SSH.
export TF_VAR_admin_ip=127.0.0.1
tfvars="$root/infra/merchants/$merchant.tfvars"
state_bucket=ucp-integrator-tfstate
state_key="merchants/$merchant/terraform.tfstate"

# rclone on the state bucket's own keys (the backups token can't read it).
state_r2() {
  docker run --rm -i \
    -e RCLONE_CONFIG_STATE_TYPE=s3 -e RCLONE_CONFIG_STATE_PROVIDER=Cloudflare \
    -e RCLONE_CONFIG_STATE_ENDPOINT="$r2_endpoint" -e RCLONE_CONFIG_STATE_NO_CHECK_BUCKET=true \
    -e RCLONE_CONFIG_STATE_ACCESS_KEY_ID="$AWS_ACCESS_KEY_ID" \
    -e RCLONE_CONFIG_STATE_SECRET_ACCESS_KEY="$AWS_SECRET_ACCESS_KEY" \
    "$rclone_image" "$@" 2> >(grep -v 'rclone.conf" not found' >&2)
}

step "preflight"
[ -z "$(tofu_output live droplet_ip)" ] || fail "$merchant is on: run tools/infra/down.sh $merchant first"
# Nothing the state has lost track of, either.
leftover="$(doctl compute droplet list --tag-name "ucp-merchant-$merchant" -o json | jq -r '.[].name')"
[ -z "$leftover" ] || fail "DigitalOcean still has a Droplet tagged ucp-merchant-$merchant ($leftover): run tools/infra/down.sh $merchant, or delete it by hand"
held="$(tofu_in live state list 2> /dev/null || true)"
[ -z "$held" ] || fail "the live state of $merchant still holds resources: $(paste -sd' ' <<< "$held"); run tools/infra/down.sh $merchant"
no_running_deploys
# A listing that fails is an error here, never "nothing to delete".
objects="$(r2 lsf -R "r2:$backup_bucket/" < /dev/null | tr -d '\r')" || fail "can't list $backup_bucket"
dumps="$(grep -E '^final/.*\.dump$' <<< "$objects" || true)"

step "what is deleted"
echo "R2:      $backup_bucket and its $(grep -c . <<< "$objects" || true) object(s), $(grep -c . <<< "$dumps" || true) of them final dumps"
echo "State:   $state_bucket/$state_key"
echo "GitHub:  the environment $(github_env) and its deploy history"
echo "Repo:    infra/merchants/$merchant.tfvars (you commit the removal)"
if $delete_local; then
  echo "Here:    $merchant_dir (secrets, .env, certificates)"
  echo "         $park_dir (local copies of the dumps)"
else
  echo "Kept:    $merchant_dir and $park_dir on this machine"
fi
echo
echo "The database of $merchant on R2 can't be brought back after this."
read -r -p "Type $merchant to remove it: " answer
[ "$answer" = "$merchant" ] || fail "stopped; nothing was changed"

step "GitHub"
set_live remove
if github_env_exists; then
  gh api -X DELETE "repos/{owner}/{repo}/environments/$(github_env)" > /dev/null
  echo "deleted $(github_env)"
else
  echo "no environment $(github_env)"
fi

step "R2"
if [ -n "$objects" ]; then
  # delete, not purge: purge first asks for the bucket's versioning, which the backups token can't read.
  r2 delete "r2:$backup_bucket/" < /dev/null
  echo "emptied $backup_bucket"
fi
# The bucket exists because the tfvars file does (infra/tofu/foundation/r2.tf). If the apply fails
# the file comes back, so the next plan doesn't see a merchant half removed.
keep="$(mktemp)"
cp "$tfvars" "$keep"
rm "$tfvars"
trap 'cp "$keep" "$tfvars"; rm -f "$keep"' ERR
plan_and_apply foundation "cloudflare_r2_bucket(_lifecycle)?\\.backups\\[\"$merchant\"\\]"
trap - ERR
rm -f "$keep"
echo "deleted $backup_bucket"

step "state"
for object in "$state_key" "$state_key.tflock"; do
  state_r2 deletefile "state:$state_bucket/$object" < /dev/null 2> /dev/null || true
done
rm -rf "$root/infra/tofu/live/.terraform/$merchant"
echo "deleted $state_bucket/$state_key"

if $delete_local; then
  step "this machine"
  rm -rf "$merchant_dir" "$park_dir"
  echo "deleted $merchant_dir and $park_dir"
fi

step "$merchant is removed"
echo "Commit the removal of infra/merchants/$merchant.tfvars."
$delete_local || echo "Still on this machine: $merchant_dir and $park_dir. Its entry in the password manager is yours to delete."
