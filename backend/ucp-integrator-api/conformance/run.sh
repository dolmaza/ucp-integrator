#!/usr/bin/env bash
# Runs the official UCP conformance suite against a gateway with the mock-shop connector published,
# then gates the result on expected_failures.txt.
#   CONFORMANCE_DIR    a checkout of github.com/Universal-Commerce-Protocol/conformance (required)
#   API_URL            the gateway (default http://localhost:8080)
#   AGENT_PROFILE_URL  where the gateway reaches the suite's mock agent profile
#                      (default http://host.docker.internal:8285/profiles/agent.json, for an api in compose)
#   WEBHOOK_BASE_URL   where the Worker reaches the suite's mock webhook receiver for order events
#                      (default http://host.docker.internal:8284, for a worker in compose)
# The gateway must accept an http agent profile on a private address: Ucp__AllowInsecureProfileUrls=true.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
api_url="${API_URL:-http://localhost:8080}"
agent_profile_url="${AGENT_PROFILE_URL:-http://host.docker.internal:8285/profiles/agent.json}"
webhook_base_url="${WEBHOOK_BASE_URL:-http://host.docker.internal:8284}"
: "${CONFORMANCE_DIR:?set CONFORMANCE_DIR to a checkout of the conformance suite}"

python3 "$here/prepare.py" "$api_url"

log="$(mktemp)"
# --no-sources: use the published ucp-sdk the suite pins, not a sibling checkout of python-sdk.
(cd "$CONFORMANCE_DIR" && uv run --no-sources ucp-conformance \
  --server_url="$api_url" \
  --agent_profile_url="$agent_profile_url" \
  --webhook_base_url="$webhook_base_url" \
  --conformance_input="$here/conformance_input.json" \
  --fixture_config="$here/test_fixtures.json" \
  --test_data_dir="$here/test_data" \
  --suite="${SUITE:-core,shopping}" \
  "$@") 2>&1 | tee "$log" || true

python3 "$here/check_results.py" "$log"
