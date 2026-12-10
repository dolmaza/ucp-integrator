#!/usr/bin/env bash
# Lets this machine's current address reach a live merchant's SSH, after the ISP changed it: the
# live stack's admin_ip is this address, so an apply of its firewall replaces the old one.
#   tools/infra/allow-my-ip.sh <merchant>
# The admin console's allow-list is separate: ADMIN_ALLOWED_IPS in the merchant's .env, on this
# machine and on the server.
set -euo pipefail
# shellcheck source=tools/infra/lib.sh
source "$(dirname "$0")/lib.sh"

[ $# -eq 1 ] || fail "usage: tools/infra/allow-my-ip.sh <merchant>"
need tofu jq curl
load_tofu_env
use_merchant "$1"
[ -n "$(tofu_output live droplet_ip)" ] || fail "$merchant is off (no live Droplet); tools/infra/up.sh lets you in itself"
tofu_in live apply -input=false -auto-approve -target=digitalocean_firewall.main > /dev/null
echo "SSH to $merchant is open to $TF_VAR_admin_ip only."
