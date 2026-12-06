"""Filters, status words, `safe_next`, flash lines and the shared look."""

import httpx2
import pytest
from fastapi import FastAPI, Request
from fastapi.responses import HTMLResponse

from flitt_ap2_layer.api import rfc3339
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.web import filters, nav, status
from flitt_ap2_layer.web.nav import safe_next

pytestmark = pytest.mark.anyio


def test_money() -> None:
    assert filters.money(8000, "GEL") == "80.00 GEL"
    assert filters.money(5, "GEL") == "0.05 GEL"
    assert filters.money(123456, "USD") == "1234.56 USD"
    assert filters.money(-150, "GEL") == "-1.50 GEL"


def test_when_is_tbilisi_time() -> None:
    assert filters.when(1_796_552_100) == "6 Dec 2026, 14:15"  # 10:15 UTC is 14:15 +04


def test_rfc3339() -> None:
    assert rfc3339(1_796_552_100) == "2026-12-06T10:15:00Z"


def test_short_kid() -> None:
    assert filters.short_kid("ab12cd34ef56gh78") == "agent key ab12cd34…"


def test_agent_text_strips_controls_and_bidi_and_caps() -> None:
    raw = "Pay‮ now\u0007 please​\nok"
    assert filters.agent_text(raw) == "Pay now please\nok"
    assert filters.agent_text("x" * 100, 80) == "x" * 79 + "…"
    assert filters.agent_text(None) == ""


def test_stamp_escapes_and_colours() -> None:
    html = str(filters.stamp(status.BLOCKED))
    assert html == '<span class="stamp stamp-refused">Blocked</span>'


@pytest.mark.parametrize(
    ("value", "expected"),
    [
        ("/limits/lp_1", "/limits/lp_1"),
        ("/card?next=/limits/lp_1", "/card?next=/limits/lp_1"),
        ("//evil.example", "/"),
        ("/\\evil.example", "/"),
        ("https://evil.example/", "/"),
        ("evil", "/"),
        ("", "/"),
        (None, "/"),
        ("/ok\r\nSet-Cookie: x", "/"),
    ],
)
def test_safe_next(value: str | None, expected: str) -> None:
    assert safe_next(value) == expected


@pytest.mark.parametrize(
    ("rows", "word"),
    [
        (("denied", None, None), "Blocked"),
        (("refused", None, None), "Refused by you"),
        (("pending_approval", None, None), "Waiting for your approval"),
        (("allowed", "issued", None), "Allowed, not yet paid"),
        (("approved", "issued", None), "Approved, not yet paid"),
        (("allowed", "expired", None), "Expired unused"),
        (("allowed", "released", None), "Expired unused"),
        (("allowed", "redeemed", "charging"), "Being confirmed"),
        (("allowed", "redeemed", "needs_review"), "Being confirmed"),
        (("allowed", "redeemed", "charged"), "Paid"),
        (("approved", "redeemed", "declined"), "Declined by the bank"),
        (("allowed", "redeemed", "refunded"), "Refunded"),
    ],
)
def test_status_words(rows: tuple[str, str | None, str | None], word: str) -> None:
    assert status.status_of(*rows).en == word


def test_partly_refunded_and_georgian_fallback() -> None:
    assert (
        status.status_of("allowed", "redeemed", "charged", refunded=100) == status.PARTLY_REFUNDED
    )
    assert status.PAID.word("ka") == "გადახდილია"  # T29 filled GEORGIAN


def test_blocked_reasons() -> None:
    assert status.blocked_reason("mandate_invalid_signature", "agent.key_mismatch") == (
        "A different agent tried to use your limits",
        None,
    )
    assert status.blocked_reason("transaction_replayed", None)[0] == (
        "This purchase was already requested"
    )
    assert status.blocked_reason("mandate_scope_mismatch", "payment.reference") == (
        "Did not match your limits",
        "payment.reference",
    )


async def test_flash_lines_show_once_on_the_shared_look(
    app: FastAPI, ctx: AppContext, client: httpx2.AsyncClient
) -> None:
    async def post(request: Request) -> object:
        request.session["user"] = "demo"
        nav.flash(request, "Limits active. Return to your chat.")
        return nav.see_other("/test-page/view")

    async def view(request: Request) -> HTMLResponse:
        return ctx.templates.TemplateResponse(request, "error.html", {"text": "A page"})

    app.add_api_route("/test-page/post", post, methods=["POST"])
    app.add_api_route("/test-page/view", view)
    redirect = await client.post("/test-page/post")
    assert redirect.status_code == 303 and redirect.headers["location"] == "/test-page/view"
    page = await client.get("/test-page/view")
    assert "Limits active. Return to your chat." in page.text
    assert 'href="/audit"' in page.text and ">demo<" in page.text
    assert "Demo sign-in, no real identity check" in page.text
    again = await client.get("/test-page/view")
    assert "Limits active" not in again.text
