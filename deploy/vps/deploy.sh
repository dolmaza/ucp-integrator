#!/usr/bin/env bash
# Runs a release: pins UCP_VERSION in .env, pulls its images, recreates what changed and waits for health.
# Used by hand and by the deploy workflow over SSH (.github/workflows/deploy.yml).
#   ./deploy.sh 1.2.0
# Downtime: a few seconds while the api restarts (one server, recreate strategy). The api applies database
# migrations on start; migrations only move forward, so rolling back to a version older than the schema is a
# restore, not a redeploy (docs/runbooks/deploy-vps.md, "Roll back").
set -euo pipefail
cd "$(dirname "$0")"

version="${1:?usage: deploy.sh <version, e.g. 1.2.0>}"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]] || { echo "not a version: $version" >&2; exit 2; }
[[ -f .env ]] || { echo ".env missing: run init.sh first" >&2; exit 2; }

previous="$(sed -n 's/^UCP_VERSION=//p' .env)"
sed -i "s|^UCP_VERSION=.*|UCP_VERSION=$version|" .env
echo "Deploying $version (was ${previous:-none})"

docker compose pull --quiet api worker ui
if ! docker compose up -d --remove-orphans --wait --wait-timeout 180; then
  echo "The stack did not become healthy on $version." >&2
  docker compose ps
  docker compose logs --tail 100 api worker >&2
  exit 1
fi

# The same probes Caddy relies on, through Caddy, so TLS and routing are covered too.
admin_domain="$(sed -n 's/^ADMIN_DOMAIN=//p' .env)"
ucp_domain="$(sed -n 's/^UCP_DOMAIN=//p' .env)"
for url in "https://$admin_domain/health" "https://$ucp_domain/.well-known/ucp"; do
  for attempt in $(seq 1 30); do
    if curl -fsS -o /dev/null "$url"; then echo "ok       $url"; continue 2; fi
    sleep 2
  done
  echo "failed   $url" >&2
  exit 1
done

docker image prune -f --filter "until=720h" >/dev/null
echo "Deployed $version"
