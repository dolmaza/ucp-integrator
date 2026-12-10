#!/usr/bin/env bash
# OpenTofu on one stack of infra/tofu/, with the secrets of ~/.ucp-integrator/tofu.env loaded and
# the state on R2:
#   tools/infra/tofu.sh foundation plan
#   tools/infra/tofu.sh foundation apply
#   tools/infra/tofu.sh live <merchant> plan
# The live stack is one state per merchant; it gets the merchant's file from infra/merchants/ and
# this machine's address as the one let through to SSH.
set -euo pipefail
# shellcheck source=tools/infra/lib.sh
source "$(dirname "$0")/lib.sh"

usage="usage: tools/infra/tofu.sh foundation <tofu command> [args…] | live <merchant> <tofu command> [args…]"
[ $# -ge 2 ] || fail "$usage"
need tofu jq curl ssh-keygen
load_tofu_env

stack="$1"
shift
if [ "$stack" = live ]; then
  [ $# -ge 2 ] || fail "$usage"
  use_merchant "$1"
  shift
fi
tofu_in "$stack" "$@"
