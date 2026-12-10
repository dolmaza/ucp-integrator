#!/usr/bin/env bash
# Shared by the scripts in tools/infra/, which run OpenTofu and the moves of on-demand merchants from
# the operator's machine (docs/plans/on-demand-infrastructure.md). Sourced, never run.
set -euo pipefail

# Git Bash rewrites POSIX-looking paths in the arguments of every Windows program it starts.
export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' MSYS2_ENV_CONV_EXCL='*'

root="$(git -C "$(dirname "${BASH_SOURCE[0]}")" rev-parse --show-toplevel)"
cd "$root"

# Secrets live outside the repository (plan D7). Master copies are in the password manager.
secrets_dir="${UCP_SECRETS_DIR:-$HOME/.ucp-integrator}"
tofu_env="$secrets_dir/tofu.env"
# The key releases use to reach every Droplet as the user deploy; its public half is in the
# foundation stack and its private half is the DEPLOY_SSH_KEY secret of the GitHub Environments.
deploy_key="${UCP_DEPLOY_KEY:-$HOME/.ssh/ucp-integrator-deploy}"
# shellcheck disable=SC2034 # used by the scripts that source this file
rclone_image=rclone/rclone:1.68.2
# The image deploy/vps/compose.yml runs, for pg_restore --list on this machine.
# shellcheck disable=SC2034
postgres_image=postgres:18.1
# Where the bundle lives on a Droplet (docs/runbooks/deploy-vps.md).
# shellcheck disable=SC2034
remote_dir=/opt/ucp-integrator

step() { printf '\n\033[1m== %s\033[0m\n' "$*"; }
fail() {
  printf '\033[31merror:\033[0m %s\n' "$*" >&2
  exit 1
}
need() { for tool in "$@"; do command -v "$tool" > /dev/null || fail "$tool is not installed"; done; }
# jq for Windows ends its lines with \r\n, and an id read from it keeps the \r, which doctl refuses
# ("invalid control character in URL"). Every script here gets plain \n. With pipefail, jq's own
# exit status (jq -e) still decides.
jq() { command jq "$@" | tr -d '\r'; }
# A path on this machine as Windows programs (docker, tofu, jq) take it.
winpath() { cygpath -m "$1" 2> /dev/null || printf '%s\n' "$1"; }
# A new temporary folder, in the form winpath gives.
scratch_dir() { winpath "$(mktemp -d)"; }

# Reads one key of a KEY='value' file as data. The files are never sourced: they hold pasted
# secrets, and shell syntax in one of them would run.
env_value() {
  local file="$1" key="$2"
  [ -r "$file" ] || fail "$file is missing (tools/infra/tofu.env.example says what goes in it)"
  # tr: a file saved on Windows ends its lines with \r\n.
  tr -d '\r' < "$file" | grep -m1 "^$key=" | cut -d= -f2- | sed "s/^'\(.*\)'$/\1/" || true
}
require_value() {
  local value
  value="$(env_value "$1" "$2")"
  [ -n "$value" ] && [ "$value" != change-me ] || fail "$2 is not set in $1"
  printf '%s\n' "$value"
}

# What OpenTofu needs: the Cloudflare and DigitalOcean tokens, the inputs that aren't code, and the
# state bucket's keys and passphrase. AWS_* here are the keys of the R2 bucket
# ucp-integrator-tfstate, for the backend only. doctl reads the same DigitalOcean token.
load_tofu_env() {
  local account admin_key_file
  account="$(require_value "$tofu_env" CLOUDFLARE_ACCOUNT_ID)"
  CLOUDFLARE_API_TOKEN="$(require_value "$tofu_env" CLOUDFLARE_API_TOKEN)"
  DIGITALOCEAN_TOKEN="$(require_value "$tofu_env" DO_TOKEN)"
  DIGITALOCEAN_ACCESS_TOKEN="$DIGITALOCEAN_TOKEN"
  TF_VAR_cloudflare_account_id="$account"
  # Empty until the domain is bought; only the live stack asks for it.
  TF_VAR_cloudflare_zone_id="$(env_value "$tofu_env" CLOUDFLARE_ZONE_ID)"
  TF_VAR_state_passphrase="$(require_value "$tofu_env" TOFU_STATE_PASSPHRASE)"
  admin_key_file="$(env_value "$tofu_env" ADMIN_PUBLIC_KEY_FILE)"
  admin_key_file="${admin_key_file:-$HOME/.ssh/id_ed25519.pub}"
  admin_key_file="${admin_key_file/#\~/$HOME}"
  [ -s "$admin_key_file" ] || fail "no SSH public key at $admin_key_file (ADMIN_PUBLIC_KEY_FILE in $tofu_env)"
  [ -s "$deploy_key.pub" ] || fail "no deploy key at $deploy_key.pub (infra/README.md says how to make it)"
  TF_VAR_deploy_public_key="$(cat "$deploy_key.pub")"
  TF_VAR_admin_public_key="$(cat "$admin_key_file")"
  # DigitalOcean knows a key by its MD5 fingerprint, whatever name it was given.
  TF_VAR_admin_key_fingerprint="$(ssh-keygen -E md5 -lf "$admin_key_file" | awk '{print $2}')"
  TF_VAR_admin_key_fingerprint="${TF_VAR_admin_key_fingerprint#MD5:}"
  # The operator's private key is the public one without .pub.
  # shellcheck disable=SC2034 # used by the scripts that source this file
  admin_key="${admin_key_file%.pub}"
  AWS_ACCESS_KEY_ID="$(require_value "$tofu_env" TFSTATE_ACCESS_KEY)"
  AWS_SECRET_ACCESS_KEY="$(require_value "$tofu_env" TFSTATE_SECRET_KEY)"
  AWS_ENDPOINT_URL_S3="https://$account.r2.cloudflarestorage.com"
  export CLOUDFLARE_API_TOKEN DIGITALOCEAN_TOKEN DIGITALOCEAN_ACCESS_TOKEN TF_VAR_cloudflare_account_id \
    TF_VAR_cloudflare_zone_id TF_VAR_state_passphrase TF_VAR_deploy_public_key TF_VAR_admin_public_key \
    TF_VAR_admin_key_fingerprint \
    AWS_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY AWS_ENDPOINT_URL_S3
  # Never read a shared AWS profile by mistake.
  export AWS_PROFILE='' AWS_CONFIG_FILE=/dev/null AWS_SHARED_CREDENTIALS_FILE=/dev/null
  r2_endpoint="https://$account.r2.cloudflarestorage.com"
}

# Runs OpenTofu in one stack (infra/tofu/<stack>), initialised against the R2 backend first.
# The live stack is one state per merchant (use_merchant first): its own state key, its own data
# folder under .terraform/, the merchant's tfvars file and this machine's address for SSH.
tofu_ready=
applying_saved_plan=
tofu_in() {
  local stack="$1"
  shift
  local dir="$root/infra/tofu/$stack" id="$stack" data_dir init_args=()
  [ -d "$dir" ] || fail "no stack $stack in infra/tofu"
  data_dir="$dir/.terraform"
  unset TF_DATA_DIR TF_CLI_ARGS_plan TF_CLI_ARGS_apply TF_CLI_ARGS_destroy TF_CLI_ARGS_refresh TF_CLI_ARGS_import
  if [ "$stack" = live ]; then
    [ -n "$merchant" ] || fail "the live stack is per merchant: tools/infra/tofu.sh live <merchant> <command>"
    id="live:$merchant"
    data_dir="$dir/.terraform/$merchant"
    init_args=(-backend-config="key=merchants/$merchant/terraform.tfstate")
    # Relative to the stack's folder, where tofu runs.
    local var_file="-var-file=../../merchants/$merchant.tfvars"
    TF_DATA_DIR="$(winpath "$data_dir")"
    TF_VAR_merchant="$merchant"
    TF_VAR_admin_ip="${TF_VAR_admin_ip:-$(my_ip)}"
    export TF_DATA_DIR TF_VAR_merchant TF_VAR_admin_ip
    export TF_CLI_ARGS_plan="$var_file" TF_CLI_ARGS_destroy="$var_file" TF_CLI_ARGS_refresh="$var_file" \
      TF_CLI_ARGS_import="$var_file"
    # A saved plan carries its variables and refuses others.
    [ -n "$applying_saved_plan" ] || export TF_CLI_ARGS_apply="$var_file"
  fi
  # Once per script run, so a provider the code added since the last run is installed. init writes
  # terraform.tfstate into the data folder once the backend is set up; a folder from an offline
  # init -backend=false has none, and needs -reconfigure.
  if [[ " $tofu_ready " != *" $id "* ]]; then
    [ -f "$data_dir/terraform.tfstate" ] || init_args+=(-reconfigure)
    tofu -chdir="$dir" init -input=false "${init_args[@]}" > /dev/null \
      || fail "tofu init failed in infra/tofu/$stack: run tools/infra/tofu.sh ${id/:/ } init to see why"
    tofu_ready="$tofu_ready $id"
  fi
  tofu -chdir="$dir" "$@"
}

# One output of a stack's state, or nothing when the stack (or the output) isn't there yet.
tofu_output() {
  tofu_in "$1" output -json 2> /dev/null | jq -r --arg name "$2" '.[$name].value // empty' 2> /dev/null || true
}

# Plans into a file, refuses a plan that destroys or replaces anything outside the addresses it is
# allowed to (a grep -E pattern; empty allows none), then applies exactly that plan. For the applies
# the scripts make on their own, without a prompt.
plan_and_apply() {
  local stack="$1" may_replace="$2" work unexpected
  work="$(scratch_dir)"
  tofu_in "$stack" plan -input=false -out="$work/plan" > "$work/plan.txt" || {
    cat "$work/plan.txt" >&2
    fail "tofu plan on $stack failed"
  }
  tofu_in "$stack" show -json "$work/plan" > "$work/plan.json"
  unexpected="$(jq -r '.resource_changes[] | select(.change.actions | index("delete")) | .address' "$work/plan.json" \
    | { if [ -n "$may_replace" ]; then grep -vE "^($may_replace)"; else cat; fi; } || true)"
  if [ -n "$unexpected" ]; then
    grep -E '^\s+# ' "$work/plan.txt" >&2 || true
    fail "the $stack plan would destroy or replace: $(paste -sd' ' <<< "$unexpected"); nothing was applied"
  fi
  grep -E '^\s+# |^Plan:|^No changes' "$work/plan.txt" || true
  applying_saved_plan=1
  tofu_in "$stack" apply -input=false "$work/plan" > /dev/null
  applying_saved_plan=
  rm -rf "$work"
}

my_ip() { curl -fsS https://api.ipify.org; }

# --- Merchants ------------------------------------------------------------------------------------
# A merchant is a file in infra/merchants/ and a folder of secrets on this machine. use_merchant
# sets the names every later helper reads.
merchant=
valid_merchant_name() { [[ "$1" =~ ^[a-z][a-z0-9-]{0,18}[a-z0-9]$ ]]; }
merchant_names() {
  local file
  for file in "$root"/infra/merchants/*.tfvars; do
    [ -e "$file" ] && basename "$file" .tfvars
  done
}
# shellcheck disable=SC2034 # the names are read by the scripts that source this file
use_merchant() {
  valid_merchant_name "$1" || fail "'$1' is not a merchant name: 2 to 20 lowercase letters, digits and hyphens, starting with a letter"
  merchant="$1"
  [ -f "$root/infra/merchants/$merchant.tfvars" ] \
    || fail "no merchant $merchant in infra/merchants (tools/infra/new-merchant.sh makes one)"
  # .env and secrets/ as the server holds them (deploy/vps), and the files up.sh and down.sh keep.
  merchant_dir="$secrets_dir/merchants/$merchant"
  # The live Droplet's address, written by up.sh and removed by down.sh.
  host_file="$merchant_dir/host"
  # Caddy's certificates and ACME account, parked by down.sh. They hold private keys, so they stay
  # on this machine with the other secrets, not on R2.
  caddy_archive="$merchant_dir/caddy-data.tgz"
  # The local copy of the final dumps. Never in the folder that holds the vault master key.
  park_dir="${UCP_PARK_DIR:-$HOME/ucp-integrator-park}/$merchant"
  backup_bucket="ucp-integrator-backups-$merchant"
  # As the live stack names them (infra/tofu/live).
  firewall_name="ucp-$merchant"
}
# One setting of the merchant's tfvars file, or the default given.
merchant_setting() {
  local value
  value="$(tr -d '\r' < "$root/infra/merchants/$merchant.tfvars" | sed -n "s/^$1[[:space:]]*=[[:space:]]*//p" | head -1 | tr -d '"' | sed 's/[[:space:]]*#.*//')"
  printf '%s\n' "${value:-$2}"
}

# --- GitHub ---------------------------------------------------------------------------------------
# Each merchant has an environment, merchant-<name>, holding where releases deploy to; the
# repository variable LIVE_MERCHANTS is the JSON list of the merchants that are on, which
# release.yml deploys to (.github/workflows/deploy.yml).
github_env() { printf 'merchant-%s\n' "$merchant"; }
github_env_exists() { gh api "repos/{owner}/{repo}/environments/$(github_env)" > /dev/null 2>&1; }
live_merchants() { gh variable get LIVE_MERCHANTS 2> /dev/null || echo '[]'; }
set_live() { # add | remove
  local next
  case "$1" in
    add) next="$(live_merchants | jq -c --arg m "$merchant" '. + [$m] | unique')" ;;
    remove) next="$(live_merchants | jq -c --arg m "$merchant" '. - [$m]')" ;;
    *) fail "set_live add|remove" ;;
  esac
  gh variable set LIVE_MERCHANTS --body "$next" > /dev/null
}
# A release, rollback or deploy that is running would meet a server that is going away.
no_running_deploys() {
  local workflow status
  for workflow in release.yml rollback.yml deploy.yml; do
    for status in in_progress queued waiting; do
      [ "$(gh run list --workflow "$workflow" --status "$status" --json databaseId -q length)" = 0 ] \
        || fail "a $workflow run is $status: wait for it (or cancel it), then run this again"
    done
  done
}

confirm_word() {
  local word="$1" prompt="$2" answer
  read -r -p "$prompt Type $word to go on: " answer
  [ "$answer" = "$word" ] || fail "stopped; nothing was changed"
}

# --- R2 -------------------------------------------------------------------------------------------
# rclone in Docker with one remote, r2, on the backups token of tofu.env. The merchant's park folder
# is /park.
r2() {
  mkdir -p "$park_dir"
  docker run --rm -i -v "$(winpath "$park_dir"):/park" \
    -e RCLONE_CONFIG_R2_TYPE=s3 -e RCLONE_CONFIG_R2_PROVIDER=Cloudflare \
    -e RCLONE_CONFIG_R2_ENDPOINT="$r2_endpoint" \
    -e RCLONE_CONFIG_R2_NO_CHECK_BUCKET=true \
    -e RCLONE_CONFIG_R2_ACCESS_KEY_ID="$(require_value "$tofu_env" BACKUP_R2_ACCESS_KEY)" \
    -e RCLONE_CONFIG_R2_SECRET_ACCESS_KEY="$(require_value "$tofu_env" BACKUP_R2_SECRET_KEY)" \
    "$rclone_image" "$@" 2> >(grep -v 'rclone.conf" not found' >&2)
}
# The names of the final dumps in the merchant's bucket, oldest first. Lists from the bucket's root,
# so a token that can't read the bucket is an error and never looks like "no dumps".
final_dumps() {
  r2 lsf -R "r2:$backup_bucket/" --include '/final/*.dump' < /dev/null | tr -d '\r' | sed 's|^final/||' | sort
}
# The same remote as a config file, for rclone on the Droplet (backup.sh, park.sh, unpark.sh).
rclone_conf() {
  cat << EOF
[r2]
type = s3
provider = Cloudflare
endpoint = $r2_endpoint
access_key_id = $(require_value "$tofu_env" BACKUP_R2_ACCESS_KEY)
secret_access_key = $(require_value "$tofu_env" BACKUP_R2_SECRET_KEY)
no_check_bucket = true
EOF
}

# --- The Droplet ----------------------------------------------------------------------------------
ssh_opts=(-o BatchMode=yes -o ConnectTimeout=20 -o ServerAliveInterval=30)
# As deploy (docker group, owns /opt/ucp-integrator), with the deploy key.
as_deploy() {
  local host="$1"
  shift
  ssh "${ssh_opts[@]}" -i "$deploy_key" -o IdentitiesOnly=yes "deploy@$host" "$@"
}
# As ucp (the operator, sudo), with the operator's key.
as_owner() {
  local host="$1"
  shift
  ssh "${ssh_opts[@]}" -i "$admin_key" -o IdentitiesOnly=yes "ucp@$host" "$@"
}
# Sends a script of this repository to the Droplet and runs it from the file with no input: run as
# `bash -s`, the first command that reads stdin (docker compose exec) would swallow the rest of it.
# remote_env, when set, is NAME=value words put in front of the command.
remote_env=
run_script() {
  local host="$1" script="$2"
  shift 2
  tr -d '\r' < "$root/$script" | as_deploy "$host" "cat > /var/tmp/$(basename "$script")"
  # shellcheck disable=SC2086 # remote_env is words on purpose
  as_deploy "$host" $remote_env bash "/var/tmp/$(basename "$script")" "${@@Q}" '< /dev/null'
}

# Lets this machine reach port 22 of the merchant's firewall until the script ends, unless a rule
# for it is already there (the operator's address changed since the last apply).
ssh_fw_id=
ssh_fw_ip=
close_ssh() {
  [ -z "$ssh_fw_ip" ] || doctl compute firewall remove-rules "$ssh_fw_id" \
    --inbound-rules "protocol:tcp,ports:22,address:$ssh_fw_ip/32" > /dev/null 2>&1 || true
}
open_ssh() {
  local host="$1" ip
  ssh_fw_id="$(doctl compute firewall list -o json | jq -r --arg name "$firewall_name" '.[] | select(.name == $name) | .id' | head -1)"
  [ -n "$ssh_fw_id" ] || fail "no firewall named $firewall_name"
  ip="$(my_ip)"
  if ! doctl compute firewall get "$ssh_fw_id" -o json | jq -e --arg me "$ip/32" '
    .[0].inbound_rules[] | select(.protocol == "tcp" and .ports == "22") | .sources.addresses[]? | select(. == $me)' > /dev/null; then
    doctl compute firewall add-rules "$ssh_fw_id" --inbound-rules "protocol:tcp,ports:22,address:$ip/32"
    ssh_fw_ip="$ip"
  fi
  # A new firewall rule takes a few seconds to apply.
  for _ in $(seq 1 12); do as_deploy "$host" true 2> /dev/null && return 0; sleep 5; done
  as_deploy "$host" true
}
