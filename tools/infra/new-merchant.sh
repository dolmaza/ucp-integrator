#!/usr/bin/env bash
# Adds a merchant: its file in infra/merchants/ and, on this machine, the secrets and settings its
# server will run with. Nothing is created in the cloud and nothing is billed.
#
#   tools/infra/new-merchant.sh <name> <admin e-mail> [--mock-shop]
#
# <admin e-mail> is the first Admin of the console and the Let's Encrypt contact. --mock-shop is for
# a demo merchant: the mock shop runs beside the gateway.
#
# Safe to run again: an existing file or secret is kept (a new vault master key would make every
# stored credential unreadable). Then: commit the tfvars file, apply the foundation stack so the
# merchant's backups bucket exists, and tools/infra/up.sh <name>.
set -euo pipefail
# shellcheck source=tools/infra/lib.sh
source "$(dirname "$0")/lib.sh"

usage="usage: tools/infra/new-merchant.sh <name> <admin e-mail> [--mock-shop]"
name="${1:-}" email="${2:-}" mock_shop=false
[ -n "$name" ] && [ -n "$email" ] || fail "$usage"
case "${3:-}" in
  --mock-shop) mock_shop=true ;;
  "") ;;
  *) fail "$usage" ;;
esac
valid_merchant_name "$name" || fail "'$name' is not a merchant name: 2 to 20 lowercase letters, digits and hyphens, starting with a letter"
[[ "$email" == *@*.* ]] || fail "'$email' is not an e-mail address"
need openssl curl gh

step "infra/merchants/$name.tfvars"
vars="infra/merchants/$name.tfvars"
if [ -f "$vars" ]; then
  echo "keep     $vars"
else
  cat > "$vars" << EOF
# The merchant $name. The file's name is the merchant's name. The foundation stack makes a backups
# bucket for every file here; the live stack reads the values.

region = "fra1"
size   = "s-2vcpu-4gb"

# Runs the mock shop on the same Droplet. Never for a real merchant.
mock_shop = $mock_shop
EOF
  echo "created  $vars"
fi
use_merchant "$name"

step "$merchant_dir"
# The same generator a self-hosted server runs, writing here instead of beside itself. Ownership is
# set on the Droplet by up.sh.
mkdir -p "$merchant_dir"
chmod 700 "$secrets_dir" "$secrets_dir/merchants" "$merchant_dir" 2> /dev/null || true
UCP_INIT_DIR="$merchant_dir" UCP_INIT_LOCAL=1 bash deploy/vps/init.sh "$email"

env_file="$merchant_dir/.env"
set_if_empty() { # key, value
  if [ -z "$(sed -n "s/^$1=[[:space:]]*//p" "$env_file")" ]; then
    sed -i "s|^$1=.*|$1=$2|" "$env_file"
    echo "set      $1=$2"
  fi
}
# The example's placeholder, not an empty value.
sed -i "s|^ACME_EMAIL=ops@example.ge$|ACME_EMAIL=$email|" "$env_file"
# The console opens only to this machine's address until the operator widens it.
set_if_empty ADMIN_ALLOWED_IPS "$(my_ip)/32"
# The mock shop's overlay (deploy/vps/compose.mock-shop.yml): its own key and webhook secret, never
# the development defaults, which are public. up.sh fills in SHOP_DOMAIN.
if [ "$(merchant_setting mock_shop false)" = true ] && ! grep -q '^COMPOSE_FILE=' "$env_file"; then
  cat >> "$env_file" << EOF

# The mock shop beside the gateway (compose.mock-shop.yml).
COMPOSE_FILE=compose.yml:compose.mock-shop.yml
SHOP_DOMAIN=
MOCK_SHOP_API_KEY=$(openssl rand -hex 24)
MOCK_SHOP_WEBHOOK_SECRET=$(openssl rand -hex 24)
EOF
  echo "added    the mock shop's settings"
fi

step "GitHub environment $(github_env)"
# Where releases find this merchant's server (up.sh fills it in). You are its required reviewer:
# a deploy to the merchant waits for your approval.
if github_env_exists; then
  echo "keep     $(github_env)"
else
  reviewer="$(gh api user --jq .id | tr -d '\r')"
  if gh api -X PUT "repos/{owner}/{repo}/environments/$(github_env)" --input - > /dev/null 2>&1 \
    <<< "{\"reviewers\":[{\"type\":\"User\",\"id\":$reviewer}]}"; then
    echo "created  $(github_env), deploys approved by you"
  elif gh api -X PUT "repos/{owner}/{repo}/environments/$(github_env)" > /dev/null; then
    echo "created  $(github_env) WITHOUT required reviewers (the repository's plan does not offer them):"
    echo "         a release deploys to this merchant with no approval"
  fi
fi

step "next"
cat << EOF
1. Review $env_file: ADMIN_ALLOWED_IPS lists who may open the admin console.
   UCP_VERSION, UCP_DOMAIN and ADMIN_DOMAIN are filled in by up.sh on every up.
2. Copy $merchant_dir to the password manager. secrets/vault-master-key
   cannot be recovered, and the database cannot be read without it.
3. Commit $vars.
4. tools/infra/tofu.sh foundation apply      the merchant's backups bucket
5. tools/infra/up.sh $name
EOF
