"""The one error body for every mapped exception kind, and the frozen code table."""

import re
from pathlib import Path

import httpx2
import pytest
from fastapi import FastAPI
from pydantic import BaseModel
from sqlalchemy import text
from sqlalchemy.exc import OperationalError

from ap2_mandates import errors as pkg
from ap2_mandates.errors import Ap2Error
from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import AppContext

pytestmark = pytest.mark.anyio

SECRET = "ap2t_do-not-log-this-token"


class Amount(BaseModel):
    amount: int


@pytest.fixture
def routes(app: FastAPI, ctx: AppContext) -> FastAPI:
    async def api_error() -> None:
        raise ApiError(
            402,
            ec.CHARGE_DECLINED,
            message="declined by the bank",
            payment_id="pay_1",
            decline_reason="do_not_honor",
            expected="80.00 GEL",
        )

    async def ap2_error() -> None:
        raise Ap2Error(pkg.MANDATE_EXPIRED, pkg.RULE_TIME_EXP, "expired", received="1")

    async def validated(body: Amount) -> dict[str, int]:
        return {"amount": body.amount}

    async def crash() -> None:
        token = SECRET  # a local the traceback must not print
        raise RuntimeError(f"boom {len(token)}")

    async def sql_crash() -> None:
        async with ctx.engines.write.begin() as conn:
            await conn.execute(text("INSERT INTO missing_table VALUES (:t)"), {"t": SECRET})

    async def busy() -> None:
        raise OperationalError("UPDATE x", {}, Exception("database is locked"))

    async def page_error() -> None:
        raise ApiError(403, "csrf_invalid")

    app.add_api_route("/agent/v1/test/api-error", api_error)
    app.add_api_route("/agent/v1/test/ap2-error", ap2_error)
    app.add_api_route("/agent/v1/test/validated", validated, methods=["POST"])
    app.add_api_route("/shop/v1/test/crash", crash)
    app.add_api_route("/shop/v1/test/sql-crash", sql_crash)
    app.add_api_route("/shop/v1/test/busy", busy)
    app.add_api_route("/test-page/error", page_error, methods=["POST"])
    return app


def _check_body(response: httpx2.Response, status: int, code: str) -> dict:
    assert response.status_code == status
    body = response.json()
    error = body["error"]
    assert error["code"] == code
    assert error["request_id"] == response.headers["x-request-id"]
    assert error["doc"] == f"CONTRACTS.md#err-{code}"
    assert error["fix"] and isinstance(error["retryable"], bool)
    assert error["side_effects"] in {"none", "complete", "unknown"}
    return body


async def test_api_error(routes: FastAPI, client: httpx2.AsyncClient) -> None:
    body = _check_body(await client.get("/agent/v1/test/api-error"), 402, "charge_declined")
    assert body["payment_id"] == "pay_1" and body["decline_reason"] == "do_not_honor"
    assert body["error"]["expected"] == "80.00 GEL" and "received" not in body["error"]
    assert body["error"]["message"] == "declined by the bank"
    assert "retry_after_seconds" not in body["error"]


async def test_ap2_error(routes: FastAPI, client: httpx2.AsyncClient) -> None:
    body = _check_body(await client.get("/agent/v1/test/ap2-error"), 403, "mandate_expired")
    assert body["error"]["rule"] == "time.exp" and body["error"]["received"] == "1"
    assert body["error"]["fix"].startswith("Close the mandate again")


async def test_validation_error(routes: FastAPI, client: httpx2.AsyncClient) -> None:
    response = await client.post("/agent/v1/test/validated", json={"amount": "eighty"})
    body = _check_body(response, 422, "request_invalid")
    assert body["error"]["rule"] == "amount"


async def test_not_found_and_method_not_allowed(
    routes: FastAPI, client: httpx2.AsyncClient
) -> None:
    _check_body(await client.get("/agent/v1/nothing-here"), 404, "not_found")
    _check_body(await client.delete("/.well-known/jwks.json"), 405, "method_not_allowed")


async def test_unhandled_error_is_500_and_logs_no_secret(
    routes: FastAPI, client: httpx2.AsyncClient, capsys: pytest.CaptureFixture[str]
) -> None:
    response = await client.get("/shop/v1/test/crash")
    body = _check_body(response, 500, "internal_error")
    assert body["error"]["retryable"] is False and body["error"]["side_effects"] == "unknown"
    err = capsys.readouterr().err
    assert "unhandled_error" in err and response.headers["x-request-id"] in err
    assert SECRET not in err


async def test_sql_error_logs_no_bound_parameter(
    routes: FastAPI, client: httpx2.AsyncClient, capsys: pytest.CaptureFixture[str]
) -> None:
    response = await client.get("/shop/v1/test/sql-crash")
    _check_body(response, 500, "internal_error")
    err = capsys.readouterr().err
    assert "missing_table" in err and SECRET not in err


async def test_busy_database(routes: FastAPI, client: httpx2.AsyncClient) -> None:
    response = await client.get("/shop/v1/test/busy")
    body = _check_body(response, 503, "busy")
    assert body["error"]["retryable"] is True and body["error"]["retry_after_seconds"] == 1
    assert response.headers["retry-after"] == "1"


async def test_user_door_errors_render_the_error_page(
    routes: FastAPI, client: httpx2.AsyncClient
) -> None:
    response = await client.get("/no-such-page")
    assert response.status_code == 404
    assert response.headers["content-type"].startswith("text/html")
    assert "This page does not exist." in response.text
    assert "Demo sign-in, no real identity check" in response.text
    assert (
        response.headers["content-security-policy"] == "default-src 'self'; frame-ancestors 'none'"
    )
    assert response.headers["x-request-id"]
    page = await client.post("/test-page/error")
    assert page.status_code == 403 and "This form has expired" in page.text


async def test_card_not_saved_fix_names_the_public_url(
    app: FastAPI, client: httpx2.AsyncClient
) -> None:
    async def no_card() -> None:
        raise ApiError(409, ec.CARD_NOT_SAVED)

    app.add_api_route("/agent/v1/test/no-card", no_card)
    body = _check_body(await client.get("/agent/v1/test/no-card"), 409, "card_not_saved")
    assert "http://localhost:8090/card" in body["error"]["fix"]


def test_every_code_has_status_fix_retryable_and_side_effects() -> None:
    assert pkg.CODES <= set(ec.CODES)
    for code, entry in ec.CODES.items():
        assert 400 <= entry.status < 600, code
        assert entry.fix.strip(), code
        assert isinstance(entry.retryable, bool), code
        assert entry.side_effects in {"none", "complete", "unknown"}, code
    retryable = {code for code, entry in ec.CODES.items() if entry.retryable}
    assert retryable == {
        "busy",
        "psp_unavailable",
        "refund_in_progress",
        "gateway_unreachable",
        "charge_in_progress",
    }
    assert ec.CODES["charge_in_progress"].side_effects == "unknown"
    assert ec.CODES["internal_error"].side_effects == "unknown"


@pytest.mark.integration
def test_every_code_has_an_anchor_in_contracts() -> None:
    contracts = Path(__file__).resolve().parents[1] / "CONTRACTS.md"
    content = contracts.read_text(encoding="utf-8")
    anchors = set(re.findall(r"err-([a-z_]+)", content))
    assert set(ec.CODES) <= anchors
