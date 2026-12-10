#!/usr/bin/env bash
# First-time setup on the server: generates the secrets and service passwords. Safe to re-run: it never
# overwrites a secret that exists (a new vault master key would make every stored credential unreadable).
#   ./init.sh admin@example.ge
# tools/infra/new-merchant.sh runs it on the operator's machine instead, for a server that is built
# later: UCP_INIT_DIR is where the files go, and UCP_INIT_LOCAL=1 leaves their ownership to up.sh.
set -euo pipefail
bundle="$(cd "$(dirname "$0")" && pwd)"
cd "${UCP_INIT_DIR:-$bundle}"

admin_email="${1:?usage: init.sh <bootstrap admin e-mail>}"
app_uid=1654   # $APP_UID of the .NET runtime images

umask 077
mkdir -p secrets

write_once() { # name, then the command that prints the value
  local name="$1"; shift
  if [[ -s "secrets/$name" ]]; then echo "keep     secrets/$name"; else "$@" > "secrets/$name"; echo "created  secrets/$name"; fi
}

jwt_key() { openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt; }
master_key() { openssl rand -base64 32 | tr -d '\r\n'; }
# Used once, for the first Admin, who must change it at first sign-in.
first_password() { printf '%s-Aa1!' "$(openssl rand -base64 18 | tr -d '/+=\r\n')"; }

write_once jwt-signing-key.pem jwt_key
write_once vault-master-key master_key
# Holds the old master key only while one is being rotated out (docs/runbooks/rotate-master-key.md).
[[ -e secrets/vault-master-key-previous ]] || { : > secrets/vault-master-key-previous; echo "created  secrets/vault-master-key-previous (empty)"; }
write_once bootstrap-admin-email printf %s "$admin_email"
write_once bootstrap-admin-password first_password

# The containers run as the app user, and secrets are bind-mounted with the host's ownership.
if [[ -z "${UCP_INIT_LOCAL:-}" ]]; then
  chown "$app_uid:$app_uid" secrets/* 2>/dev/null || sudo chown "$app_uid:$app_uid" secrets/*
fi
chmod 0400 secrets/*

if [[ ! -f .env ]]; then
  cp "$bundle/.env.example" .env
  sed -i "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=$(openssl rand -hex 24)|" .env
  sed -i "s|^RABBITMQ_PASSWORD=.*|RABBITMQ_PASSWORD=$(openssl rand -hex 24)|" .env
  sed -i "s|^REDIS_PASSWORD=.*|REDIS_PASSWORD=$(openssl rand -hex 24)|" .env
  chmod 600 .env
  echo "created  .env (fill in UCP_VERSION, UCP_DOMAIN, ADMIN_DOMAIN, ACME_EMAIL, ADMIN_ALLOWED_IPS)"
else
  echo "keep     .env"
fi

echo
echo "First Admin: $admin_email"
echo "Its one-time password:  sudo cat $(pwd)/secrets/bootstrap-admin-password"
echo "Back up secrets/vault-master-key now, away from the database backups: without it they cannot be read."
