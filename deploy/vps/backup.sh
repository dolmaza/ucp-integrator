#!/usr/bin/env bash
# Nightly database backup (cron, see docs/runbooks/deploy-vps.md). Keeps BACKUP_KEEP_DAYS of compressed,
# custom-format dumps in BACKUP_DIR and, when BACKUP_REMOTE is set, copies each one off the server with rclone.
# The dumps hold vault-encrypted credentials and signing keys and field-encrypted personal data: they are useless
# without secrets/vault-master-key, which is backed up separately and never beside them.
set -euo pipefail
cd "$(dirname "$0")"

backup_dir="${BACKUP_DIR:-/var/backups/ucp-integrator}"
keep_days="${BACKUP_KEEP_DAYS:-14}"
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
file="$backup_dir/ucp_integrator-$stamp.dump"

mkdir -p "$backup_dir"
chmod 700 "$backup_dir"

docker compose exec -T postgres pg_dump -U ucp -d ucp_integrator --format=custom --compress=9 > "$file.partial"
mv "$file.partial" "$file"
chmod 600 "$file"
echo "wrote $file ($(du -h "$file" | cut -f1))"

if [[ -n "${BACKUP_REMOTE:-}" ]]; then
  rclone copy "$file" "$BACKUP_REMOTE"
  echo "copied to $BACKUP_REMOTE"
fi

find "$backup_dir" -name 'ucp_integrator-*.dump' -mtime "+$keep_days" -delete
