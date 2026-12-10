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
    TF_VAR_cloudflare_zone_id TF_VAR_state_passphrase TF_VAR_deploy_public_key TF_VAR_admin_key_fingerprint \
    AWS_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY AWS_ENDPOINT_URL_S3
  # Never read a shared AWS profile by mistake.
  export AWS_PROFILE='' AWS_CONFIG_FILE=/dev/null AWS_SHARED_CREDENTIALS_FILE=/dev/null
}

# Runs OpenTofu in one stack (infra/tofu/<stack>), initialised against the R2 backend first.
tofu_ready=
tofu_in() {
  local stack="$1"
  shift
  local dir="$root/infra/tofu/$stack"
  [ -d "$dir" ] || fail "no stack $stack in infra/tofu"
  # Once per script run, so a provider the code added since the last run is installed. init writes
  # .terraform/terraform.tfstate once the backend is set up; a .terraform folder alone (from an
  # offline init -backend=false) isn't enough, and needs -reconfigure.
  if [[ " $tofu_ready " != *" $stack "* ]]; then
    local reconfigure=()
    [ -f "$dir/.terraform/terraform.tfstate" ] || reconfigure=(-reconfigure)
    tofu -chdir="$dir" init -input=false "${reconfigure[@]}" > /dev/null \
      || fail "tofu init failed in infra/tofu/$stack: run tofu -chdir=infra/tofu/$stack init to see why"
    tofu_ready="$tofu_ready $stack"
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
  tofu_in "$stack" apply -input=false "$work/plan" > /dev/null
  rm -rf "$work"
}

confirm_word() {
  local word="$1" prompt="$2" answer
  read -r -p "$prompt Type $word to go on: " answer
  [ "$answer" = "$word" ] || fail "stopped; nothing was changed"
}
