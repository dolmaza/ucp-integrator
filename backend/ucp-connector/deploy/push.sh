#!/usr/bin/env bash
# Deploys the committed HEAD to the VM and (re)starts the Compose stack. Run from the repo root.
# The VM keeps its own .env (PUBLIC_HOST, GATEWAY_ENCRYPTION_KEY, MERCHANT_URL), created on the first deploy and never
# copied back. Pass MERCHANT_URL=<integrator base URL> to set or change the merchant.
set -euo pipefail
HOST=${HOST:-ucp-gateway-ge.swedencentral.cloudapp.azure.com}
SSH_KEY=${SSH_KEY:-$HOME/.ssh/ucp_gateway_ed25519}
vm() { ssh -i "$SSH_KEY" -o StrictHostKeyChecking=accept-new "azureuser@$HOST" "$@"; }

vm "cloud-init status --wait >/dev/null; mkdir -p ~/ucp-gateway"
git archive --format=tar HEAD | vm "tar -x -C ~/ucp-gateway"
vm "cd ~/ucp-gateway && [ -f .env ] || printf 'PUBLIC_HOST=%s\nGATEWAY_ENCRYPTION_KEY=%s\n' '$HOST' \"\$(python3 -c 'import os,base64;print(base64.urlsafe_b64encode(os.urandom(32)).decode())')\" > .env && chmod 600 .env"
if [ -n "${MERCHANT_URL:-}" ]; then
  vm "cd ~/ucp-gateway && sed -i '/^MERCHANT_URL=/d' .env && printf 'MERCHANT_URL=%s\n' '$MERCHANT_URL' >> .env"
fi
vm "cd ~/ucp-gateway && sudo docker compose up -d --build --remove-orphans && sudo docker compose ps --format '{{.Service}} {{.State}}'"
"$(dirname "$0")/check-profile.sh" "$HOST"
