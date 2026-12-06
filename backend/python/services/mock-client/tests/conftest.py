"""Fixtures for the mock client's tests: settings, the stand-in gateway, and a fake layer.

The fake layer is TEST-ONLY. It stays for the tests of the client alone (the shop's
answer mapping: 202, 402, holds, retries), which the real layer cannot be made to give
on demand; the real end-to-end run is `services/flitt-ap2-layer/tests/e2e/`. It is
written from CONTRACTS.md (sections 3, 6, 10 and the pages of part 03 section 9.7): a
few Starlette routes that answer with the contract's example bodies, sign real mandates
and receipts, and verify every agent request's signature and every payment chain with
`ap2_mandates`. It never imports the layer.
"""

import os
import secrets
import time
from collections.abc import Callable
from dataclasses import dataclass, field
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

import httpx2
import pytest
from starlette.applications import Starlette
from starlette.requests import Request
from starlette.responses import HTMLResponse, JSONResponse, RedirectResponse, Response
from starlette.routing import Route

from ap2_mandates import checkout_jwt, httpsig, keys, mandates, receipts, verify
from ap2_mandates.constraints import (
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    Budget,
    Merchant,
    Payee,
)
from ap2_mandates.keys import Jwk
from mock_client.gateway import create_gateway_app
from mock_client.settings import SHOP_A, SHOP_B, Settings

LAYER_URL = "http://localhost:8090"
DEMO_PASSWORD = "demo-password"
SHOPS = [
    {
        "id": SHOP_A,
        "name": "Shop A",
        "website": "http://mock-gateway-a.localhost:8091",
        "gateway_url": "http://mock-gateway-a.localhost:8091",
    },
    {
        "id": SHOP_B,
        "name": "Shop B",
        "website": "http://mock-gateway-b.localhost:8091",
        "gateway_url": "http://mock-gateway-b.localhost:8091",
    },
]
SHOP_KEYS = {"dev-shop-a-key-not-a-secret": SHOP_A, "dev-shop-b-key-not-a-secret": SHOP_B}


@pytest.fixture
def anyio_backend() -> str:
    return "asyncio"


@pytest.fixture
def settings(tmp_path: Path) -> Settings:
    return Settings(
        data_dir=tmp_path / "data",
        layer_url=LAYER_URL,
        demo_password=DEMO_PASSWORD,
        poll_interval_seconds=0,
        hold_timeout_seconds=1,
    )


@pytest.fixture
def gateway_app(settings: Settings) -> Starlette:
    return create_gateway_app(settings.data_dir)


def rfc3339(epoch: float) -> str:
    return datetime.fromtimestamp(int(epoch), UTC).strftime("%Y-%m-%dT%H:%M:%SZ")


def error_body(http_status: int, code: str, rule: str | None, **extra: Any) -> JSONResponse:
    """The error body of CONTRACTS.md 2.1."""
    request_id = f"req_{secrets.token_hex(4)}"
    error = {
        "code": code,
        "rule": rule,
        "message": f"fake layer: {code}",
        "fix": f"fix for {code}",
        "retryable": False,
        "side_effects": "none",
        "request_id": request_id,
        "doc": f"CONTRACTS.md#err-{code}",
    }
    return JSONResponse(
        {**extra, "error": error}, http_status, headers={"X-Request-Id": request_id}
    )


@dataclass
class FakeLayer:
    """State of the fake layer, readable by the tests."""

    consent: Jwk = field(default_factory=keys.generate_es256)
    receipt_key: Jwk = field(default_factory=keys.generate_es256)
    card_saved: bool = True
    deny: tuple[str, str] | None = None  # (code, rule) for every payment request
    audit_broken: bool = False
    proposals: dict[str, dict[str, Any]] = field(default_factory=dict)
    requests: dict[str, dict[str, Any]] = field(default_factory=dict)
    tokens: dict[str, dict[str, Any]] = field(default_factory=dict)
    payments: dict[str, dict[str, Any]] = field(default_factory=dict)
    sessions: dict[str, str] = field(default_factory=dict)  # session id -> csrf
    signed: list[tuple[str, str, tuple[str, ...]]] = field(default_factory=list)
    calls: list[str] = field(default_factory=list)

    def agent_key(self, keyid: str) -> dict[str, object] | None:
        for proposal in self.proposals.values():
            if keys.kid_of(proposal["agent_jwk"]) == keyid:
                return proposal["agent_jwk"]
        return None


def fake_layer_app(state: FakeLayer) -> Starlette:  # noqa: C901 - one route table
    issuer = LAYER_URL

    async def signed(request: Request, body_key: dict[str, object] | None = None) -> None:
        body = await request.body()
        lookup: Callable[[str], dict[str, object] | None] = (
            (lambda kid: body_key if body_key and keys.kid_of(body_key) == kid else None)
            if body_key is not None
            else state.agent_key
        )
        verified = httpsig.verify_request(
            request.method, str(request.url), request.headers, body, lookup
        )
        state.signed.append((request.method, request.url.path, verified.covered_components))

    def session_of(request: Request) -> str | None:
        sid = request.cookies.get("session")
        return sid if sid in state.sessions else None

    async def shops(request: Request) -> JSONResponse:
        state.calls.append("shops")
        return JSONResponse({"shops": SHOPS})

    async def propose(request: Request) -> Response:
        data = await request.json()
        await signed(request, data["agent_jwk"])
        state.calls.append("propose")
        proposal_id = f"lp_{secrets.token_hex(4)}"
        state.proposals[proposal_id] = {"status": "proposed", **data}
        return JSONResponse(
            {
                "proposal_id": proposal_id,
                "status": "proposed",
                "confirm_url": f"{issuer}/limits/{proposal_id}",
                "expires_at": rfc3339(time.time() + 1800),
                "issuer": issuer,
            },
            201,
        )

    async def read_proposal(request: Request) -> Response:
        await signed(request)
        state.calls.append("read_proposal")
        proposal = state.proposals[request.path_params["pid"]]
        if proposal["status"] != "confirmed":
            return JSONResponse({"status": proposal["status"], "issuer": issuer})
        return JSONResponse(
            {
                "status": "confirmed",
                "mandate_set_id": "ms_1",
                "mandates": {
                    "checkout": proposal["pair"].open_checkout,
                    "payment": proposal["pair"].open_payment,
                },
                "instrument": {"id": "card_1", "type": "card", "description": "Visa 4242"},
                "issuer": issuer,
            }
        )

    def confirm(proposal: dict[str, Any]) -> None:
        merchants = [Merchant(id=s["id"], name=s["name"], website=s["website"]) for s in SHOPS]
        payees = [Payee(id=s["id"], name=s["name"], website=s["website"]) for s in SHOPS]
        proposal["pair"] = mandates.issue_open_pair(
            checkout_constraints=[AllowedMerchants(allowed=merchants)],
            payment_constraints=[
                AmountRange(currency="GEL", max=proposal["amount_max"]),
                Budget(max=proposal["budget_max"], currency="GEL"),
                AllowedPayees(allowed=payees),
            ],
            agent_jwk=proposal["agent_jwk"],
            consent_key=state.consent,
            now=int(time.time()),
            valid_days=proposal["valid_days"],
        )
        proposal["status"] = "confirmed"

    async def payment_request(request: Request) -> Response:
        await signed(request)
        state.calls.append("payment_request")
        data = await request.json()
        request_id = f"pr_{secrets.token_hex(4)}"
        if state.deny is not None:
            code, rule = state.deny
            return error_body(
                403, code, rule, payment_request_id=request_id, status="denied", receipt="eyJ"
            )
        jwt = data["checkout_jwt"]
        transaction_id = checkout_jwt.checkout_hash(jwt)
        chain = verify.verify_chain(
            data["payment_mandate"],
            root_keys={keys.kid_of(state.consent): keys.public_jwk(state.consent)},
            own_root_kids={keys.kid_of(state.consent)},
            kind="payment",
            expected_aud=issuer,
            expected_nonce=transaction_id,
            now=int(time.time()),
        )
        token = f"ap2t_{secrets.token_urlsafe(32)}"
        closed = chain.closed_content
        state.tokens[token] = {
            "request_id": request_id,
            "checkout_hash": transaction_id,
            "amount": closed.payment_amount.amount,
            "shop": closed.payee.id,
            "reference": chain.reference,
        }
        state.requests[request_id] = {"status": "allowed", "token": token, "payment": None}
        return JSONResponse(
            {
                "payment_request_id": request_id,
                "status": "allowed",
                "token": token,
                "token_expires_at": rfc3339(time.time() + 600),
            },
            201,
        )

    async def read_request(request: Request) -> Response:
        await signed(request)
        state.calls.append("read_request")
        row = state.requests[request.path_params["rid"]]
        body: dict[str, Any] = {"status": row["status"], "token_expires_at": rfc3339(0)}
        if row["payment"] is None:
            body |= {"token": row["token"], "token_state": "issued"}
        else:
            body |= {"token_state": "redeemed", "payment": row["payment"]}
        return JSONResponse(body)

    async def charge(request: Request) -> Response:
        state.calls.append("charge")
        shop = SHOP_KEYS.get(request.headers.get("authorization", "").removeprefix("Bearer "))
        if shop is None:
            return error_body(401, "shop_key_invalid", None)
        data = await request.json()
        token = state.tokens.get(data["token"])
        if token is None:
            return error_body(404, "token_unknown", None)
        if token["shop"] != shop:
            return error_body(403, "token_wrong_shop", None)
        payment_id = f"pay_{secrets.token_hex(4)}"
        claims = receipts.PaymentReceipt(
            status="Success",
            iss=issuer,
            iat=int(time.time()),
            reference=token["reference"],
            payment_id=payment_id,
            jti=payment_id,
            transaction_id=token["checkout_hash"],
            amount=token["amount"],
            currency="GEL",
            payee_id=shop,
            simulated=True,
        )
        receipt = receipts.sign_receipt(claims, receipt_key=state.receipt_key)
        payment = {"payment_id": payment_id, "status": "charged", "receipt": receipt}
        state.payments[payment_id] = payment
        state.requests[token["request_id"]]["payment"] = payment
        return JSONResponse({**payment, "simulated": True})

    async def jwks(request: Request) -> Response:
        return JSONResponse(
            {
                "keys": [
                    keys.public_jwk(state.consent, with_kid=True) | {"ap2_role": "consent"},
                    keys.public_jwk(state.receipt_key, with_kid=True) | {"ap2_role": "receipt"},
                ]
            }
        )

    async def login(request: Request) -> Response:
        if request.method == "GET":
            sid = secrets.token_hex(8)
            state.sessions[sid] = secrets.token_hex(8)
            page = HTMLResponse(
                '<form method="post" action="/login">'
                f'<input type="hidden" name="csrf_token" value="{state.sessions[sid]}">'
                '<input type="hidden" name="next" value="">'
                '<label>Name <input name="name" value=""></label>'
                '<label>Password <input name="password" type="password"></label>'
                "<button>Sign in</button></form>"
            )
            page.set_cookie("session", sid)
            return page
        form = await request.form()
        sid = session_of(request)
        if sid is None or form.get("csrf_token") != state.sessions[sid]:
            return HTMLResponse("csrf", 403)
        if form.get("password") != DEMO_PASSWORD or form.get("name") != "demo":
            return HTMLResponse("Wrong name or password", 401)
        state.calls.append("sign_in")
        return RedirectResponse("/", 303)

    async def limits_page(request: Request) -> Response:
        sid = session_of(request)
        pid = request.path_params["pid"]
        if sid is None:
            return RedirectResponse(f"/login?next=/limits/{pid}", 303)
        if request.method == "POST":
            form = await request.form()
            if form.get("csrf_token") != state.sessions[sid] or not state.card_saved:
                return HTMLResponse("refused", 403)
            if form.get("decision") == "allow":
                confirm(state.proposals[pid])
                state.calls.append("allow")
            return RedirectResponse("/", 303)
        disabled = "" if state.card_saved else " disabled"
        return HTMLResponse(
            f'<form method="post"><input type="hidden" name="csrf_token" '
            f'value="{state.sessions[sid]}">'
            f'<button type="submit" name="decision" value="allow"{disabled}>Allow these limits'
            '</button><button type="submit" name="decision" value="refuse">Refuse</button></form>'
        )

    async def card_page(request: Request) -> Response:
        sid = session_of(request)
        if sid is None:
            return RedirectResponse("/login?next=/card", 303)
        if request.method == "POST":
            state.card_saved = True
            state.calls.append("save_card")
            return RedirectResponse("/card", 303)
        return HTMLResponse(
            f'<form method="post"><input type="hidden" name="csrf_token" '
            f'value="{state.sessions[sid]}"><button>Save a card</button></form>'
        )

    async def audit_page(request: Request) -> Response:
        if session_of(request) is None:
            return RedirectResponse("/login?next=/audit", 303)
        state.calls.append("audit")
        verified = "no" if state.audit_broken else "yes"
        return HTMLResponse(f"<p>Chain verified: {verified}</p>")

    return Starlette(
        routes=[
            Route("/agent/v1/shops", shops),
            Route("/agent/v1/limits/proposals", propose, methods=["POST"]),
            Route("/agent/v1/limits/proposals/{pid}", read_proposal),
            Route("/agent/v1/payment-requests", payment_request, methods=["POST"]),
            Route("/agent/v1/payment-requests/{rid}", read_request),
            Route("/shop/v1/charges", charge, methods=["POST"]),
            Route("/.well-known/jwks.json", jwks),
            Route("/login", login, methods=["GET", "POST"]),
            Route("/limits/{pid}", limits_page, methods=["GET", "POST"]),
            Route("/card", card_page, methods=["GET", "POST"]),
            Route("/audit", audit_page),
        ]
    )


@pytest.fixture
def fake_layer() -> FakeLayer:
    return FakeLayer()


@pytest.fixture
def layer_app(fake_layer: FakeLayer) -> Starlette:
    return fake_layer_app(fake_layer)


@pytest.fixture
def transports(
    layer_app: Starlette, gateway_app: Starlette
) -> tuple[httpx2.ASGITransport, httpx2.ASGITransport]:
    """ASGI transports for the fake layer and the stand-in gateway."""
    return httpx2.ASGITransport(app=layer_app), httpx2.ASGITransport(app=gateway_app)


@pytest.fixture
def cli_env(monkeypatch: pytest.MonkeyPatch, settings: Settings) -> None:
    """The environment `python -m mock_client` reads, pointing at the test's data dir."""
    for name in list(os.environ):
        if name.startswith("MOCK_") or name in {"DEMO_USER", "DEMO_PASSWORD"}:
            monkeypatch.delenv(name)
    monkeypatch.setenv("MOCK_DATA_DIR", str(settings.data_dir))
    monkeypatch.setenv("MOCK_LAYER_URL", LAYER_URL)
    monkeypatch.setenv("MOCK_POLL_INTERVAL_SECONDS", "0")
    monkeypatch.setenv("DEMO_PASSWORD", DEMO_PASSWORD)
