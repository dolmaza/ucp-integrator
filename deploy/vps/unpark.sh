#!/usr/bin/env bash
# Restores a parked dump into a new server's empty database, before the api first starts
# (tools/infra/up.sh sends this file and runs it on the Droplet).
#
#   unpark.sh <bucket> <key> <sha256>
#
# Runs once: after a restore it leaves .restored, and a second run does nothing. It refuses a
# database that already has tables, so it can never replace live data; restore.sh does that, on
# purpose and after a confirmation.
set -euo pipefail
cd "${UCP_DIR:-/opt/ucp-integrator}"

bucket="${1:?usage: unpark.sh <bucket> <key> <sha256>}"
key="${2:?usage: unpark.sh <bucket> <key> <sha256>}"
expected="${3:?usage: unpark.sh <bucket> <key> <sha256>}"
marker=.restored

if [[ -f "$marker" ]]; then
  echo "already restored: $(cat "$marker")"
  exit 0
fi

work="${BACKUP_DIR:-/var/backups/ucp-integrator}"
mkdir -p "$work"
file="$work/restore.dump"
rclone copyto "r2:$bucket/$key" "$file"
chmod 600 "$file"
actual="$(sha256sum "$file" | cut -d' ' -f1)"
[[ "$actual" == "$expected" ]] || { echo "$key: sha256 is $actual, expected $expected" >&2; exit 1; }

docker compose up -d --wait postgres
tables="$(docker compose exec -T postgres psql -U ucp -d ucp_integrator -Atc \
  "select count(*) from information_schema.tables where table_schema = 'public'" < /dev/null)"
[[ "$tables" == 0 ]] || { echo "the database already has $tables tables; not restoring over it (restore.sh does that)" >&2; exit 1; }

docker compose exec -T postgres pg_restore -U ucp -d ucp_integrator --no-owner --exit-on-error < "$file"
printf '%s\n' "$key" > "$marker"
rm -f "$file"
echo "restored $key"
