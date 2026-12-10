#!/usr/bin/env bash
# OpenTofu on one stack of infra/tofu/, with the secrets of ~/.ucp-integrator/tofu.env loaded and
# the state on R2:
#   tools/infra/tofu.sh foundation plan
#   tools/infra/tofu.sh foundation apply
set -euo pipefail
# shellcheck source=tools/infra/lib.sh
source "$(dirname "$0")/lib.sh"

[ $# -ge 2 ] || fail "usage: tools/infra/tofu.sh <stack> <tofu command> [args…]"
need tofu jq ssh-keygen
load_tofu_env

stack="$1"
shift
tofu_in "$stack" "$@"
