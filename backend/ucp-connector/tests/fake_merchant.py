"""A stand-in for the UCP integrator (github.com/dolmaza/ucp-integrator), UCP 2026-08-25, for tests.

It mirrors what the gateway depends on: the routes under /ucp/v1, snake_case JSON shapes, the checkout readiness
rules, the agent gate (RFC 9421 request signatures checked against the agent profile's top-level keys[], approval
queue, rate limits) and signed responses.
"""

import json
import re
import time
import uuid
from dataclasses import dataclass, field

import httpx2
from cryptography.hazmat.primitives.asymmetric import ec
from fastapi import FastAPI, Request
from fastapi.responses import JSONResponse, Response

from gateway.signing import Message, SigningKey, content_digest, parse_signatures, sign, verify_signature

UCP_VERSION = "2026-08-25"
MAX_SIGNATURE_AGE = 300

def _product(pid: str, title: str, description: str, category: str, variants: list[tuple[str, str, int, bool]]) -> dict:
    return {
        "id": pid,
        "title": title,
        "description": {"plain": description},
        "categories": [{"value": category}],
        "media": [{"type": "image", "url": f"https://shop.example/images/{pid}.jpg"}],
        "variants": [
            {"id": vid, "sku": vid.upper(), "title": vtitle, "description": {"plain": vtitle}, "price": {"amount": price, "currency": "GEL"},
             "availability": {"available": available, "status": "in_stock" if available else "out_of_stock"}}
            for vid, vtitle, price, available in variants
        ],
    }


def default_catalog() -> dict[str, dict]:
    products = [
        _product("prod_runner", "შავი სპორტული ფეხსაცმელი", "მსუბუქი სარბენი ფეხსაცმელი, ტექსტილი.", "sneakers",
                 [("var_runner_42", "42 / შავი", 18900, True), ("var_runner_43", "43 / შავი", 18900, True)]),
        _product("prod_boot", "ტყავის ჩექმა", "ნატურალური ტყავის ზამთრის ჩექმა.", "boots",
                 [("var_boot_42", "42 / ყავისფერი", 34900, True)]),
        _product("prod_socks", "ბამბის წინდები", "სამი წყვილი.", "accessories", [("var_socks", "One size", 1500, True)]),
        _product("prod_mystery", "Mystery box", "A surprise.", "", [("var_mystery", "Box", 2000, True)]),
    ]
    return {p["id"]: p for p in products}


SHIPPING_OPTIONS = [("ship_standard", "სტანდარტული მიწოდება", 500, "2-3 დღე"), ("ship_express", "ექსპრეს მიწოდება", 1500, "მომდევნო დღე")]
DISCOUNTS = {"SAVE10": ("10% ფასდაკლება", 10)}


@dataclass
class FakeMerchant:
    """Holds the merchant's state; `app` is its ASGI app and `profile_http` fetches agent profiles."""

    profile_http: httpx2.AsyncClient | None = None
    auto_approve: bool = False
    catalog: dict[str, dict] = field(default_factory=default_catalog)
    approved_profiles: set[str] = field(default_factory=set)
    checkouts: dict[str, dict] = field(default_factory=dict)
    rate_limit_next: int = 0
    retry_after: int = 1
    forge_next: bool = False
    wallet: bool = True
    escalate_next: bool = False
    orders: dict[str, dict] = field(default_factory=dict)
    requests: list[dict] = field(default_factory=list)

    def __post_init__(self):
        self.key = SigningKey(ec.generate_private_key(ec.SECP256R1()))
        self.app = self._build_app()

    def approve(self, profile_url: str) -> None:
        self.approved_profiles.add(profile_url)

    def set_price(self, variant_id: str, amount: int) -> None:
        for product in self.catalog.values():
            for variant in product["variants"]:
                if variant["id"] == variant_id:
                    variant["price"]["amount"] = amount

    def _variant(self, variant_id: str) -> tuple[dict, dict] | None:
        for product in self.catalog.values():
            for variant in product["variants"]:
                if variant["id"] == variant_id:
                    return product, variant
        return None

    # The gate --------------------------------------------------------------------------------------------------

    async def _gate(self, request: Request, body: bytes) -> tuple[int, dict, dict] | None:
        agent = request.headers.get("ucp-agent", "")
        match = re.fullmatch(r'profile="(https?://[^"]+)"', agent.strip())
        if not match:
            return 400, {"code": "invalid_profile_url", "content": "Send a UCP-Agent header naming your profile."}, {}
        profile_url = match.group(1)
        try:
            profile = (await self.profile_http.get(profile_url)).json()
        except Exception:
            return 424, {"code": "profile_unreachable", "content": "The agent profile could not be fetched."}, {}
        if profile.get("ucp", {}).get("version") != UCP_VERSION:
            return 422, {"code": "version_unsupported", "content": "Unsupported version."}, {}

        headers = {k.lower(): v for k, v in request.headers.items()}
        if "content-digest" in headers and headers["content-digest"] != content_digest(body):
            return 400, {"code": "digest_mismatch", "content": "Content-Digest does not match the body."}, {}
        if "signature" not in headers or "signature-input" not in headers:
            return 401, {"code": "signature_missing", "content": "This business requires signed requests."}, {}
        target = request.scope.get("raw_path", request.url.path.encode()).decode()
        path, _, query = target.partition("?")
        message = Message(method=request.method, authority=request.headers["host"].lower(), path=path, query=query or None, headers=headers)
        required = ["@method", "@authority", "@path"] + (["@query"] if query else [])
        required += ["content-digest", "content-type"] if body else []
        required += [h for h in ("ucp-agent", "idempotency-key") if h in headers]
        now = time.time()
        verified = False
        for parsed in parse_signatures(headers["signature-input"], headers["signature"]):
            created = parsed.params.get("created")
            if not isinstance(created, int) or not now - MAX_SIGNATURE_AGE <= created <= now + 5:
                continue
            if any(component not in parsed.components for component in required):
                continue
            key = next((k for k in profile.get("keys", []) if k.get("kid") == parsed.params.get("keyid")), None)
            if key and verify_signature(key, message, parsed):
                verified = True
                break
        if not verified:
            return 401, {"code": "signature_invalid", "content": "No signature verified."}, {}
        if profile_url not in self.approved_profiles and not self.auto_approve:
            return 403, {"code": "profile_not_trusted", "content": "This agent is waiting for the store to approve it."}, {}
        if self.rate_limit_next > 0:
            self.rate_limit_next -= 1
            return 429, {"code": "rate_limited", "content": "Slow down."}, {"Retry-After": str(self.retry_after)}
        return None

    def _signed(self, status: int, payload: dict, extra_headers: dict | None = None) -> Response:
        body = json.dumps(payload, ensure_ascii=False).encode()
        headers = {"content-type": "application/json", "content-digest": content_digest(body)}
        headers |= sign(self.key, Message(status=status, headers=headers), ["@status", "content-digest", "content-type"], created=int(time.time()))
        if self.forge_next:
            self.forge_next = False
            body = body.replace(b"GEL", b"USD") if b"GEL" in body else body + b" "
        return Response(body, status_code=status, headers=headers | (extra_headers or {}), media_type=None)

    # Checkout logic, after the merchant's CheckoutReadiness ---------------------------------------------------------

    def _apply(self, checkout: dict, body: dict) -> None:
        if body.get("line_items") is not None:
            lines = []
            for index, line in enumerate(body["line_items"]):
                found = self._variant(line["item"]["id"])
                if found and line.get("quantity", 0) > 0:
                    lines.append({"id": f"li_{index + 1}", "variant_id": line["item"]["id"], "quantity": line["quantity"]})
            checkout["lines"] = lines
        if body.get("buyer"):
            checkout["buyer"] = {**checkout.get("buyer", {}), **body["buyer"]}
        if (body.get("discounts") or {}).get("codes") is not None:
            checkout["codes"] = [c for c in body["discounts"]["codes"] if c in DISCOUNTS]
        methods = (body.get("fulfillment") or {}).get("methods") or []
        if methods:
            method = methods[0]
            if method.get("destinations"):
                checkout["address"] = method["destinations"][0]
            for group in method.get("groups") or []:
                if group.get("selected_option_id") in {o[0] for o in SHIPPING_OPTIONS}:
                    checkout["selected"] = group["selected_option_id"]

    def _render(self, checkout: dict) -> dict:
        line_items, subtotal = [], 0
        for line in checkout["lines"]:
            product, variant = self._variant(line["variant_id"])
            price = variant["price"]["amount"]
            total = price * line["quantity"]
            subtotal += total
            line_items.append({
                "id": line["id"],
                "item": {"id": variant["id"], "title": f"{product['title']} {variant['title']}", "price": price},
                "quantity": line["quantity"],
                "totals": [{"type": "subtotal", "amount": total}, {"type": "total", "amount": total}],
            })
        applied = [{"title": DISCOUNTS[c][0], "amount": subtotal * DISCOUNTS[c][1] // 100, "code": c} for c in checkout.get("codes", [])]
        discount = sum(a["amount"] for a in applied)
        shipping = next((o[2] for o in SHIPPING_OPTIONS if o[0] == checkout.get("selected")), 0)
        totals = [{"type": "subtotal", "amount": subtotal}]
        if discount:
            totals.append({"type": "discount", "amount": -discount})
        if checkout.get("selected"):
            totals.append({"type": "fulfillment", "amount": shipping})
        totals.append({"type": "total", "amount": subtotal - discount + shipping})

        messages = []
        if not line_items:
            messages.append({"type": "error", "code": "missing", "path": "$.line_items", "content": "Add at least one item.", "severity": "recoverable"})
        buyer = checkout.get("buyer", {})
        if not buyer.get("email") and not buyer.get("phone_number"):
            messages.append({"type": "error", "code": "missing", "path": "$.buyer.email", "content": "Provide the buyer's email address or phone number.", "severity": "recoverable"})
        if not checkout.get("address"):
            messages.append({"type": "error", "code": "missing", "path": "$.fulfillment.methods[0].destinations", "content": "Provide a shipping address.", "severity": "recoverable"})
        elif not checkout.get("selected"):
            messages.append({"type": "error", "code": "missing", "path": "$.fulfillment.methods[0].groups[0].selected_option_id", "content": "Choose a shipping option.", "severity": "recoverable"})
        status = checkout["status"]
        if status not in ("canceled", "completed", "requires_escalation"):
            status = "incomplete" if messages else "ready_for_complete"
            checkout["status"] = status

        line_ids = [li["id"] for li in line_items]
        destination = dict(checkout["address"], id="dest_1") if checkout.get("address") else None
        handlers = {"com.example.wallet": [{"id": "wallet", "version": UCP_VERSION, "available_instruments": [{"type": "card"}]}]}
        return {
            "ucp": {"version": UCP_VERSION, "status": "success", "capabilities": {"dev.ucp.shopping.checkout": [{"version": UCP_VERSION}]},
                    "payment_handlers": handlers if self.wallet else {}},
            "id": checkout["id"],
            "status": status,
            "currency": "GEL",
            "line_items": line_items,
            "buyer": checkout.get("buyer"),
            "totals": totals,
            "messages": messages or None,
            "links": [{"type": "terms_of_service", "url": "https://shop.example/terms"}],
            "expires_at": "2026-12-31T00:00:00Z",
            "fulfillment": {
                "methods": [{
                    "id": "shipping_1", "type": "shipping", "line_item_ids": line_ids,
                    "destinations": [destination] if destination else [],
                    "selected_destination_id": "dest_1" if destination else None,
                    "groups": [{
                        "id": "group_1", "line_item_ids": line_ids,
                        "options": [{"id": oid, "title": title, "totals": [{"type": "total", "amount": price}], "description": {"plain": eta}}
                                    for oid, title, price, eta in SHIPPING_OPTIONS] if destination else [],
                        "selected_option_id": checkout.get("selected"),
                    }],
                }],
                "available_methods": [{"type": "shipping", "line_item_ids": line_ids}],
            },
            "discounts": {"codes": checkout.get("codes", []), "applied": applied},
        } | ({"order": checkout["order"]} if "order" in checkout else {}) | ({"continue_url": checkout["continue_url"]} if "continue_url" in checkout else {})

    # Routes -----------------------------------------------------------------------------------------------------

    def _build_app(self) -> FastAPI:
        app = FastAPI()
        merchant = self

        @app.get("/.well-known/ucp")
        def profile() -> JSONResponse:
            caps = ["dev.ucp.shopping.checkout", "dev.ucp.shopping.catalog.search", "dev.ucp.shopping.catalog.lookup",
                    "dev.ucp.shopping.fulfillment", "dev.ucp.shopping.discount", "dev.ucp.shopping.order"]
            return JSONResponse({
                "ucp": {
                    "version": UCP_VERSION,
                    "services": {"dev.ucp.shopping": [{"version": UCP_VERSION, "transport": "rest", "endpoint": "http://localhost:8080/ucp/v1"}]},
                    "capabilities": {c: [{"version": UCP_VERSION}] for c in caps},
                    "payment_handlers": {},
                },
                "keys": [merchant.key.jwk()],
            })

        async def handle(request: Request, operation) -> Response:
            body = await request.body()
            merchant.requests.append({"method": request.method, "path": request.url.path, "headers": dict(request.headers), "body": body})
            refused = await merchant._gate(request, body)
            if refused:
                status, payload, extra = refused
                return merchant._signed(status, payload, extra)
            status, payload = operation(json.loads(body) if body else {})
            return merchant._signed(status, payload)

        def search(body: dict):
            query = (body.get("query") or "").lower()
            words = [w for w in re.split(r"\s+", query) if w]
            hits = [p for p in merchant.catalog.values()
                    if not words or any(w in (p["title"] + " " + p["description"]["plain"] + " " + " ".join(c["value"] for c in p["categories"])).lower() for w in words)]
            return 200, {"ucp": {"version": UCP_VERSION, "status": "success"}, "products": [merchant._view(p) for p in hits], "pagination": {"has_next_page": False}}

        def product(body: dict):
            found = merchant.catalog.get(body.get("id", ""))
            if not found:
                return 404, {"code": "not_found", "content": "Product not found."}
            return 200, {"ucp": {"version": UCP_VERSION, "status": "success"}, "product": merchant._view(found)}

        def create(body: dict):
            checkout = {"id": f"chk_{uuid.uuid4().hex[:12]}", "status": "incomplete", "lines": []}
            merchant._apply(checkout, body)
            merchant.checkouts[checkout["id"]] = checkout
            return 201, merchant._render(checkout)

        def existing(checkout_id: str, change=None):
            def run(body: dict):
                checkout = merchant.checkouts.get(checkout_id)
                if not checkout:
                    return 404, {"code": "not_found", "content": "Checkout session not found or has expired."}
                if change:
                    err = change(checkout, body)
                    if err:
                        return err
                return 200, merchant._render(checkout)
            return run

        def update(checkout: dict, body: dict):
            if not body.get("line_items"):
                return 400, {"code": "invalid_request", "content": "`line_items` is required."}
            if checkout["status"] != "canceled":
                checkout["buyer"] = {}
                merchant._apply(checkout, body)
            return None

        def cancel(checkout: dict, _body: dict):
            checkout["status"] = "canceled"

        def complete(checkout_id: str):
            """After the integrator's /complete: the wallet token pays; `tok_declined` is declined and the checkout stays ready."""
            def run(body: dict):
                checkout = merchant.checkouts.get(checkout_id)
                if not checkout:
                    return 404, {"code": "not_found", "content": "Checkout session not found or has expired."}
                rendered = merchant._render(checkout)
                if checkout["status"] in ("completed", "requires_escalation"):
                    return 200, rendered
                instrument = ((body.get("payment") or {}).get("instruments") or [{}])[0]
                token = (instrument.get("credential") or {}).get("token")
                if not merchant.wallet or instrument.get("handler_id") != "wallet" or not token or rendered["status"] != "ready_for_complete":
                    rendered["messages"] = [{"type": "error", "code": "payment_instrument_invalid", "path": "$.payment",
                                             "content": "The store does not offer that payment handler.", "severity": "recoverable"}]
                    return 200, rendered
                if token == "tok_declined":
                    rendered["messages"] = [{"type": "error", "code": "payment_failed", "path": "$.payment",
                                             "content": "The payment was declined: The card was declined.", "severity": "recoverable"}]
                    return 200, rendered
                if merchant.escalate_next:
                    merchant.escalate_next = False
                    checkout["status"] = "requires_escalation"
                    checkout["continue_url"] = f"https://shop.example/pay/{checkout_id}"
                    return 200, merchant._render(checkout)
                order_id = str(1000 + len(merchant.orders))
                checkout["status"] = "completed"
                checkout["order"] = {"id": order_id, "label": f"GE-{order_id}", "permalink_url": f"https://shop.example/orders/{order_id}"}
                merchant.orders[order_id] = {"checkout": rendered, "token": token, "events": []}
                return 200, merchant._render(checkout)
            return run

        def order(order_id: str):
            def run(_body: dict):
                placed = merchant.orders.get(order_id)
                if not placed:
                    return 404, {"code": "not_found", "content": "Order not found."}
                rendered = placed["checkout"]
                return 200, {
                    "ucp": {"version": UCP_VERSION, "status": "success"},
                    "id": order_id, "label": f"GE-{order_id}", "checkout_id": rendered["id"],
                    "permalink_url": f"https://shop.example/orders/{order_id}",
                    "line_items": [{"id": li["id"], "item": li["item"], "totals": li["totals"], "status": "processing",
                                    "quantity": {"original": li["quantity"], "total": li["quantity"], "fulfilled": 0}}
                                   for li in rendered["line_items"]],
                    "fulfillment": {
                        "expectations": [{"id": "exp_1", "line_items": [{"id": li["id"], "quantity": li["quantity"]} for li in rendered["line_items"]],
                                          "method_type": "shipping", "destination": rendered["fulfillment"]["methods"][0]["destinations"][0]}],
                        "events": placed["events"],
                    },
                    "currency": "GEL", "totals": rendered["totals"],
                }
            return run

        @app.post("/ucp/v1/catalog/search")
        async def search_route(request: Request) -> Response:
            return await handle(request, search)

        @app.post("/ucp/v1/catalog/product")
        async def product_route(request: Request) -> Response:
            return await handle(request, product)

        @app.post("/ucp/v1/checkout-sessions")
        async def create_route(request: Request) -> Response:
            return await handle(request, create)

        @app.get("/ucp/v1/checkout-sessions/{cid}")
        async def get_route(request: Request, cid: str) -> Response:
            return await handle(request, existing(cid))

        @app.put("/ucp/v1/checkout-sessions/{cid}")
        async def update_route(request: Request, cid: str) -> Response:
            return await handle(request, existing(cid, update))

        @app.post("/ucp/v1/checkout-sessions/{cid}/cancel")
        async def cancel_route(request: Request, cid: str) -> Response:
            return await handle(request, existing(cid, cancel))

        @app.post("/ucp/v1/checkout-sessions/{cid}/complete")
        async def complete_route(request: Request, cid: str) -> Response:
            return await handle(request, complete(cid))

        @app.get("/ucp/v1/orders/{oid}")
        async def order_route(request: Request, oid: str) -> Response:
            return await handle(request, order(oid))

        return app

    def _view(self, product: dict) -> dict:
        prices = [v["price"]["amount"] for v in product["variants"]]
        view = {k: v for k, v in product.items() if k != "categories" or v[0]["value"]}
        view["price_range"] = {"min": {"amount": min(prices), "currency": "GEL"}, "max": {"amount": max(prices), "currency": "GEL"}}
        return view

