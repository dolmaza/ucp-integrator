"""Publishes a connector on a fresh gateway so the conformance suite has a store to shop at.

Usage: python prepare.py [api_url]   (default http://localhost:8080)

CONNECTOR_TEMPLATE picks the store: mock-shop (default) or woocommerce, the WooCommerce dev shop of
backend/ucp-integrator-woocommerce-plugin/dev (secret: UCP_WOO_SECRET, default the dev shop's).

Uses the development admin account seeded in Development. Idempotent: a gateway that already has a
published connector is left as it is.
"""

import json
import os
import sys
import time
import urllib.error
import urllib.request

API = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8080").rstrip("/")
ADMIN = {"email": "admin@local.dev", "password": "Dev!Passw0rd"}
TEMPLATE = os.environ.get("CONNECTOR_TEMPLATE", "mock-shop")
# Per template: the connector's name, the secrets its definition names, the hosts they may be sent to, and payment paths to add to the template's
# own (the WooCommerce template offers only the paths every shop has; the dev shop's test gateway takes wallet tokens).
STORES = {
    "mock-shop": {
        "name": "Mock shop",
        "secrets": {"mock-shop-api-key": "mock-shop-dev-key"},
        "hosts": ["mock-shop"],
        "extra_paths": [],
    },
    "woocommerce": {
        "name": "WooCommerce dev shop",
        "secrets": {"woocommerce-connector-secret": os.environ.get("UCP_WOO_SECRET", "ucp-woo-dev-secret-0123456789abcdef0123456789")},
        "hosts": [os.environ.get("UCP_WOO_HOST", "host.docker.internal")],
        "extra_paths": ["walletToken"],
    },
}
STORE = STORES[TEMPLATE]


def parse(text):
    try:
        return json.loads(text) if text else None
    except ValueError:
        return text


def call(method, path, body=None, token=None):
    request = urllib.request.Request(API + path, method=method)
    request.add_header("Content-Type", "application/json")
    if token:
        request.add_header("Authorization", "Bearer " + token)
    data = json.dumps(body).encode() if body is not None else None
    try:
        with urllib.request.urlopen(request, data, timeout=120) as response:
            text = response.read().decode()
            return response.status, parse(text)
    except urllib.error.HTTPError as error:
        text = error.read().decode()
        return error.code, parse(text)


def wait_until_healthy():
    for _ in range(90):
        try:
            if call("GET", "/alive")[0] == 200:
                return
        except OSError:
            pass
        time.sleep(2)
    sys.exit("The gateway did not come up at " + API)


def main():
    wait_until_healthy()
    status, session = call("POST", "/admin/auth/login", ADMIN)
    if status != 200:
        sys.exit(f"Login failed: {status} {session}")
    token = session["accessToken"]

    open_to_unsigned_agents(token)
    enable_wallet(token)

    status, connector = call("GET", "/admin/connector", token=token)
    if status == 200 and connector.get("activeVersion"):
        print("A connector is already published; nothing to do.")
        return

    if status == 404:
        status, body = call("POST", "/admin/connector", {"name": STORE["name"], "templateKey": TEMPLATE}, token)
        if status != 201:
            sys.exit(f"Creating the connector failed: {status} {body}")

    for name, value in STORE["secrets"].items():
        # A secret goes only to the hosts it is bound to; the store's own host is the one the connector calls.
        status, body = call("PUT", f"/admin/secrets/{name}", {"value": value, "allowedHosts": STORE["hosts"]}, token)
        if status not in (200, 201, 204):
            sys.exit(f"Storing the secret {name} failed: {status} {body}")
    add_payment_paths(token, STORE["extra_paths"])
    status, run = call("POST", "/admin/connector/versions/1/test-runs", {}, token)
    if status != 200 or not run["run"]["passed"]:
        sys.exit(f"The connector's test run failed: {status} {json.dumps(run)[:2000]}")

    status, body = call("POST", "/admin/connector/versions/1/publish", token=token)
    if status != 204:
        sys.exit(f"Publishing failed: {status} {body}")
    print(f"Published the {TEMPLATE} connector.")


def add_payment_paths(token, paths):
    if not paths:
        return
    status, version = call("GET", "/admin/connector/versions/1", token=token)
    if status != 200:
        sys.exit(f"Reading the draft failed: {status} {version}")
    definition = version["definition"]
    missing = [p for p in paths if p not in definition["paymentPaths"]]
    if not missing:
        return
    definition["paymentPaths"] += missing
    status, body = call("PUT", "/admin/connector/versions/1/definition",
                        {"definitionRevision": version["definitionRevision"], "definition": definition}, token)
    if status != 200:
        sys.exit(f"Adding payment paths failed: {status} {body}")


def open_to_unsigned_agents(token):
    """The suite sends unsigned requests from agents nobody approved, so admit those (ADR-0012)."""
    status, policy = call("GET", "/admin/security-policy", token=token)
    if status != 200:
        sys.exit(f"Reading the security policy failed: {status} {policy}")
    wanted = {"requireSignedRequests": False, "newAgentStatus": "allowed", "defaultRateLimitPerMinute": 100000}
    if all(policy.get(k) == v for k, v in wanted.items()):
        return
    status, body = call("PUT", "/admin/security-policy",
                        {**wanted, "revision": policy["revision"], "dataRetentionDays": policy["dataRetentionDays"]}, token)
    if status != 200:
        sys.exit(f"Opening the gateway to unsigned agents failed: {status} {body}")
    print("Opened the gateway to unsigned, auto-allowed agents.")


def enable_wallet(token):
    """The suite pays with a card token (test_data/payment_instruments.csv, handler `wallet`); the mock shop
    declines `tok_declined` and takes any other token (ADR-0013)."""
    status, settings = call("GET", "/admin/payments", token=token)
    if status != 200:
        sys.exit(f"Reading the payment settings failed: {status} {settings}")
    if any(p["path"] == "walletToken" and p["enabled"] for p in settings["paths"]):
        return
    status, body = call("PUT", "/admin/payments", {
        "revision": settings["revision"],
        "hostedPageEnabled": True,
        "cashOnDeliveryEnabled": True,
        "walletEnabled": True,
        "wallet": {
            "name": "com.google.pay",
            "version": "2026-01-11",
            "specUrl": "https://pay.google.com/gp/p/ucp/2026-01-11/",
            "schemaUrl": "https://pay.google.com/gp/p/ucp/2026-01-11/schemas/config.json",
            "configJson": json.dumps({"api_version": 2, "merchant_info": {"merchant_name": "Mock shop"}}),
        },
        "savedCard": {"enabled": False, "maxPerOrderMinor": 0, "maxPerDayMinor": 0, "categories": []},
        "acceptLiability": False,
    }, token)
    if status != 200:
        sys.exit(f"Enabling the wallet failed: {status} {body}")
    print("Enabled the wallet payment path.")


if __name__ == "__main__":
    main()
