#!/usr/bin/env bash
# What every merchant is right now: on or off, what it costs while on, and what is parked.
#   tools/infra/status.sh
# Reads only. Anything tagged ucp-integrator on DigitalOcean is listed even if no state holds it,
# so a lost state can't hide a billed resource.
set -euo pipefail
# shellcheck source=tools/infra/lib.sh
source "$(dirname "$0")/lib.sh"

need tofu jq curl doctl docker gh
load_tofu_env
# The live stack wants an address for SSH; a read needs no real one.
export TF_VAR_admin_ip=127.0.0.1

# DigitalOcean's monthly price of each size; billed by the hour.
prices="$(doctl compute size list -o json | jq -c 'map({ (.slug): .price_monthly }) | add')"
price_of() { jq -r --arg size "$1" '.[$size] // "?"' <<< "$prices"; }

total=0
for name in $(merchant_names); do
  use_merchant "$name"
  step "$merchant"
  host="$(tofu_output live droplet_ip)"
  if [ -n "$host" ]; then
    size="$(tofu_output live size)"
    price="$(price_of "$size")"
    echo "on:      $host ($size, \$$price a month)"
    echo "         https://$(tofu_output live admin_domain)"
    [ "$price" = "?" ] || total=$((total + price))
  else
    size="$(merchant_setting size s-2vcpu-4gb)"
    echo "off      (\$$(price_of "$size") a month while on: $size)"
  fi
  if [ -n "$(env_value "$tofu_env" BACKUP_R2_ACCESS_KEY)" ]; then
    dumps="$(final_dumps 2> /dev/null || true)"
    echo "parked:  $(grep -c . <<< "$dumps" || true) final dump(s)${dumps:+, newest $(tail -1 <<< "$dumps")}"
    usage="$(r2 size --json "r2:$backup_bucket" < /dev/null 2> /dev/null | jq -r '"\(.count) objects, \(.bytes / 1048576 | floor) MB"' || true)"
    echo "         $backup_bucket: ${usage:-not readable}"
  fi
  [ ! -s "$caddy_archive" ] || echo "         certificates in $caddy_archive"
  [ -d "$merchant_dir/secrets" ] || echo "         no secrets on this machine ($merchant_dir)"
done

step "DigitalOcean, tagged ucp-integrator"
doctl compute droplet list --tag-name ucp-integrator -o json \
  | jq -r '.[] | "  droplet  \(.name)  \(.networks.v4[]? | select(.type == "public") | .ip_address)  \(.size_slug)"' \
  | grep . || echo "  nothing"

step "GitHub"
echo "Releases deploy to: $(live_merchants)"

step "cost"
echo "Live merchants: about \$$total a month on DigitalOcean. Off merchants: \$0 there."
echo "R2's free tier is 10 GB in all; above it, \$0.015 per GB a month."
