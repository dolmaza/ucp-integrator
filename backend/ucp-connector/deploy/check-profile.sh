#!/usr/bin/env bash
# Check the public gateway through Caddy, including its advertised service and signing key.
set -eu -o pipefail
url="https://${1:?expected public hostname}/.well-known/ucp"
for attempt in {1..15}; do
  if curl --fail --silent --max-time 8 "$url" | python3 -c '
import json, sys
profile = json.load(sys.stdin)
services = profile["ucp"]["services"]["dev.ucp.shopping"]
valid = any(s.get("transport") == "rest" for s in services) and any(k.get("kid") for k in profile["keys"])
sys.exit(0 if valid else 1)
' 2>/dev/null; then
    echo "Verified $url"
    exit 0
  fi
  if (( attempt < 15 )); then sleep 4; fi
done
echo "Gateway profile check failed at $url" >&2
exit 1
