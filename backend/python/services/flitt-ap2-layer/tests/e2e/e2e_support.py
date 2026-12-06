"""Plain helpers of the e2e tests (not fixtures): the fake Flitt, the recording transport.

Test modules and `conftest.py` import it after `sys.path.insert(0, <this folder>)`, as
`checks_support` is imported (pytest runs with `--import-mode=importlib`).
"""

import json
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

import httpx2

from flitt_ap2_layer.flitt.signature import build_signature

DEV_REGISTRY = Path(__file__).resolve().parents[2] / "config" / "shops.dev.toml"
DEMO_PASSWORD = "demo-password"
FLITT_HOST = "pay.flitt.com"
FLITT_SECRET = "test"  # the public test merchant's key, the settings' default
SHOP_KEYS = {
    "mock-gateway-a.localhost": "dev-shop-a-key-not-a-secret",
    "mock-gateway-b.localhost": "dev-shop-b-key-not-a-secret",
}


def shop_auth(shop_id: str) -> dict[str, str]:
    return {"Authorization": f"Bearer {SHOP_KEYS[shop_id]}"}


@dataclass
class FakeFlitt:
    """Flitt's `recurring`, `status` and `reverse`, faked with signed answers that, like the
    real ones, repeat the saved-card token (`rectoken`, `response_signature_string`).

    `charge`: `approved`, `declined`, `processing` or `rejected` (a failure whose message
    repeats the saved-card token). `status`: the `order_status` a status read reports
    (`None`: the charge's). `reverse`: `approved`, `declined` or `processing`.
    `callback(order_id)` is the signed body Flitt would post to `/flitt/callback`."""

    charge: str = "approved"
    status: str | None = None
    reverse: str = "approved"
    calls: list[tuple[str, dict[str, Any]]] = field(default_factory=list)
    orders: dict[str, dict[str, Any]] = field(default_factory=dict)

    @property
    def transport(self) -> httpx2.MockTransport:
        return httpx2.MockTransport(self.handle)

    def paths(self) -> list[str]:
        return [path for path, _ in self.calls]

    @staticmethod
    def _signed(fields: dict[str, Any]) -> dict[str, Any]:
        fields = {"merchant_id": 1549901, "response_status": "success", **fields}
        fields["signature"] = build_signature(fields, FLITT_SECRET)
        return fields

    def order_fields(self, order_id: str) -> dict[str, Any]:
        order = self.orders[order_id]
        reversed_total = sum(order["reversals"].values())
        status = self.status or order["charge"]
        if status == "approved" and reversed_total == order["amount"]:
            status = "reversed"
        return {
            "order_id": order_id,
            "order_status": status,
            "amount": order["amount"],
            "currency": "GEL",
            "actual_amount": order["amount"] - reversed_total,
            "reversal_amount": reversed_total,
            "payment_id": "908070",
            "rrn": "123456789012",
            "rectoken": order["rectoken"],
            "response_signature_string": f"**********|{order['rectoken']}|...",
        }

    def callback(self, order_id: str) -> dict[str, Any]:
        return self._signed(self.order_fields(order_id))

    def handle(self, request: httpx2.Request) -> httpx2.Response:
        sent = json.loads(request.content)["request"]
        path = request.url.path
        self.calls.append((path, sent))
        order_id = sent["order_id"]
        if path == "/api/recurring":
            if self.charge == "rejected":
                failure = {
                    "response_status": "failure",
                    "error_code": "1013",
                    "error_message": f"Duplicate order_id for card {sent['rectoken']}",
                    "response_signature_string": f"**********|{sent['rectoken']}|...",
                }
                return httpx2.Response(200, json={"response": failure})
            self.orders[order_id] = {
                "amount": int(sent["amount"]),
                "rectoken": sent["rectoken"],
                "charge": self.charge,
                "reversals": {},
            }
            return httpx2.Response(
                200, json={"response": self._signed(self.order_fields(order_id))}
            )
        if path == "/api/status/order_id":
            if order_id not in self.orders:
                failure = {"response_status": "failure", "error_code": "1018"}
                return httpx2.Response(
                    200, json={"response": failure | {"error_message": "Order not found"}}
                )
            return httpx2.Response(
                200, json={"response": self._signed(self.order_fields(order_id))}
            )
        if path == "/api/reverse/order_id":
            if self.reverse == "approved":
                self.orders[order_id]["reversals"][sent["reverse_id"]] = int(sent["amount"])
            fields = {
                "order_id": order_id,
                "reverse_id": sent["reverse_id"],
                "reverse_status": self.reverse,
                "reversal_amount": int(sent["amount"]),
                "transaction_id": "2307765926",
            }
            return httpx2.Response(200, json={"response": self._signed(fields)})
        return httpx2.Response(404)


@dataclass(frozen=True)
class Exchange:
    """One call of `layer_client` and its answer, as recorded."""

    method: str
    path: str
    request_body: bytes
    status: int
    headers: dict[str, str]
    body: bytes

    def json(self) -> Any:
        return json.loads(self.body)

    @property
    def is_json(self) -> bool:
        return self.headers.get("content-type", "").startswith("application/json")


class Recording(httpx2.AsyncBaseTransport):
    """Passes every request to `inner` and appends the exchange to `log`."""

    def __init__(self, inner: httpx2.AsyncBaseTransport, log: list[Exchange]) -> None:
        self._inner = inner
        self._log = log

    async def handle_async_request(self, request: httpx2.Request) -> httpx2.Response:
        response = await self._inner.handle_async_request(request)
        body = await response.aread()
        self._log.append(
            Exchange(
                request.method,
                request.url.path,
                request.content,
                response.status_code,
                {k.lower(): v for k, v in response.headers.items()},
                body,
            )
        )
        return httpx2.Response(
            response.status_code, headers=response.headers, content=body, request=request
        )
