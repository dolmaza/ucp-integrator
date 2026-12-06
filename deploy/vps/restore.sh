#!/usr/bin/env bash
# Restores a dump made by backup.sh into the running stack's database, replacing what is there.
# The server's secrets/vault-master-key must be the one in use when the dump was taken.
#   ./restore.sh /var/backups/ucp-integrator/ucp_integrator-20261206T020000Z.dump
set -euo pipefail
cd "$(dirname "$0")"

dump="${1:?usage: restore.sh <dump file>}"
[[ -f "$dump" ]] || { echo "no such file: $dump" >&2; exit 2; }

read -r -p "This replaces the database with $dump. Type 'restore' to go on: " answer
[[ "$answer" == "restore" ]] || { echo "aborted"; exit 1; }

docker compose stop caddy worker api
docker compose exec -T postgres dropdb -U ucp --if-exists --force ucp_integrator
docker compose exec -T postgres createdb -U ucp ucp_integrator
docker compose exec -T postgres pg_restore -U ucp -d ucp_integrator --no-owner --exit-on-error < "$dump"
docker compose up -d --wait
echo "Restored $dump"
