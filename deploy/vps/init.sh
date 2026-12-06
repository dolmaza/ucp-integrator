#!/usr/bin/env bash
# First-time setup on the server: generates the secrets and service passwords. Safe to re-run: it never
# overwrites a secret that exists (a new vault master key would make every stored credential unreadable).
#   ./init.sh admin@example.ge
set -euo pipefail
cd "$(dirname "$0")"

admin_email="${1:?usage: init.sh <bootstrap admin e-mail>}"
app_uid=1654   # $APP_UID of the .NET runtime images

umask 077
mkdir -p secrets

write_once() { # name, generator command
  if [[ -s "secrets/$1" ]]; then echo "keep     secrets/$1"; else eval "$2" > "secrets/$1"; echo "created  secrets/$1"; fi
}

write_once jwt-signing-key.pem 'openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt'
write_once vault-master-key 'openssl rand -base64 32 | tr -d "\n"'
write_once bootstrap-admin-email 'printf %s "$admin_email"'
# Used once, for the first Admin, who must change it at first sign-in.
write_once bootstrap-admin-password 'printf "%s-Aa1!" "$(openssl rand -base64 18 | tr -d "/+=\n")"'

# The containers run as the app user, and secrets are bind-mounted with the host's ownership.
chown "$app_uid:$app_uid" secrets/* 2>/dev/null || sudo chown "$app_uid:$app_uid" secrets/*
chmod 0400 secrets/*

if [[ ! -f .env ]]; then
  cp .env.example .env
  sed -i "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=$(openssl rand -hex 24)|" .env
  sed -i "s|^RABBITMQ_PASSWORD=.*|RABBITMQ_PASSWORD=$(openssl rand -hex 24)|" .env
  chmod 600 .env
  echo "created  .env (fill in UCP_VERSION, UCP_DOMAIN, ADMIN_DOMAIN, ACME_EMAIL)"
else
  echo "keep     .env"
fi

echo
echo "First Admin: $admin_email"
echo "Its one-time password:  sudo cat $(pwd)/secrets/bootstrap-admin-password"
echo "Back up secrets/vault-master-key now, away from the database backups: without it they cannot be read."
