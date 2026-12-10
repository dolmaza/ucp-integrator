#!/usr/bin/env bash
# Parks the database before the server is destroyed (tools/infra/down.sh sends this file and runs it
# on the Droplet). Writes one custom-format dump to the merchant's backups bucket and prints
#   DUMP <key> <sha256>
#
#   park.sh <bucket> <prefix> <stamp> [--stop]
#
# With --stop the stack is quiesced first, so the dump is the last word: Caddy and the api stop, the
# Worker gets to publish what is left in the outbox and to empty its queue, then it stops too.
# Everything else that is pending (order webhooks waiting for a retry) is rows in the database and
# resumes after the next up. Without --stop nothing is stopped: a rehearsal on a running stack.
#
# Messages in the .parked queue failed 30 times and live only in RabbitMQ, which is not parked: with
# any there, --stop refuses to go on unless UCP_ALLOW_PARKED=1.
set -euo pipefail
cd "${UCP_DIR:-/opt/ucp-integrator}"

bucket="${1:?usage: park.sh <bucket> <prefix> <stamp> [--stop]}"
prefix="${2-}"
stamp="${3:?usage: park.sh <bucket> <prefix> <stamp> [--stop]}"
stop="${4:-}"
queue="${UCP_QUEUE:-ucp-integrator.worker}"
drain_seconds="${UCP_DRAIN_SECONDS:-600}"

unpublished() {
  docker compose exec -T postgres psql -U ucp -d ucp_integrator -Atc \
    "select count(*) from outbox_messages where published_at is null" < /dev/null
}
queue_depth() { # queue name; 0 when the queue was never declared
  docker compose exec -T rabbitmq rabbitmqctl -q list_queues name messages < /dev/null \
    | awk -v name="$1" '$1 == name { depth = $2 } END { print depth + 0 }'
}
pending() { echo "outbox $(unpublished), queue $(queue_depth "$queue"), retry $(queue_depth "$queue.retry"), parked $(queue_depth "$queue.parked")"; }

echo "before: $(pending)"
if [[ "$stop" == --stop ]]; then
  parked="$(queue_depth "$queue.parked")"
  if [[ "$parked" != 0 && "${UCP_ALLOW_PARKED:-}" != 1 ]]; then
    echo "$parked message(s) in $queue.parked would be lost: handle them (Monitoring, or the RabbitMQ shell)," >&2
    echo "or run down.sh with --allow-parked to give them up." >&2
    exit 3
  fi
  docker compose stop caddy api
  waited=0
  until [[ "$(unpublished)" == 0 && "$(queue_depth "$queue")" == 0 && "$(queue_depth "$queue.retry")" == 0 ]]; do
    if (( waited >= drain_seconds )); then
      echo "the Worker did not finish in ${drain_seconds}s: $(pending)" >&2
      exit 4
    fi
    sleep 5
    waited=$((waited + 5))
  done
  docker compose stop worker
  echo "quiesced: $(pending)"
fi

work="${BACKUP_DIR:-/var/backups/ucp-integrator}"
mkdir -p "$work"
name="ucp_integrator-$stamp.dump"
file="$work/$name"
docker compose exec -T postgres pg_dump -U ucp -d ucp_integrator --format=custom --compress=9 < /dev/null > "$file.partial"
mv "$file.partial" "$file"
chmod 600 "$file"
sha="$(sha256sum "$file" | cut -d' ' -f1)"
key="${prefix}final/$name"
rclone copyto "$file" "r2:$bucket/$key"
printf '%s  %s\n' "$sha" "$name" | rclone rcat "r2:$bucket/$key.sha256"
rm -f "$file"
echo "DUMP $key $sha"
