"""The home page `/` (T27): sign-in redirect, each block with seeded rows, budget numbers,
agent text escaping, the 2-second refresh."""

import re
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest

from flitt_ap2_layer.context import AppContext

from .home_support import Seed, checkout_jwt

pytestmark = pytest.mark.anyio

SignIn = Callable[..., Awaitable[str]]


def block(html: str, section_id: str) -> str:
    found = re.search(rf'<section id="{section_id}">(.*?)</section>', html, re.S)
    assert found is not None, f"no section {section_id}"
    return found.group(1)


def purchase_row(html: str, request_id: str) -> str:
    found = re.search(
        rf'<li id="purchase-{request_id}">(.*?)</li>\s*(?=<li id="purchase-|</ul>)', html, re.S
    )
    assert found is not None, f"no purchase row {request_id}"
    return found.group(1)


async def page(client: httpx2.AsyncClient, sign_in: SignIn) -> str:
    await sign_in(client)
    answer = await client.get("/")
    assert answer.status_code == 200
    return answer.text


async def test_without_a_session_redirects_to_login(client: httpx2.AsyncClient) -> None:
    answer = await client.get("/")
    assert answer.status_code == 303
    assert answer.headers["location"] == "/login?next=%2F"


async def test_empty_state_and_refresh(client: httpx2.AsyncClient, sign_in: SignIn) -> None:
    html = await page(client, sign_in)
    assert '<meta http-equiv="refresh" content="2">' in html
    steps = re.search(r'<ol id="first-steps">(.*?)</ol>', html, re.S)
    assert steps is not None
    assert "Save a card." in steps.group(1)
    assert "Ask your agent to propose limits." in steps.group(1)
    assert "No purchases yet." in html
    assert 'No card saved. <a href="/card">Save a card</a>' in html
    assert 'id="approvals"' not in html
    assert 'id="decline-armed"' not in html
    assert 'href="/audit"' in html and 'href="/demo"' in html


async def test_card_line_simulated_and_real(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    await seed.card(simulated=True)
    card = block(await page(client, sign_in), "card")
    assert "444455XXXXXX1111" in card
    assert "Simulated" in card
    assert "sim-secret-rectoken-value" not in card


async def test_real_card_shows_flitt_sandbox(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    await Seed(ctx).card(simulated=False)
    card = block(await page(client, sign_in), "card")
    assert "Flitt sandbox" in card and "Simulated" not in card


async def test_limit_set_with_budget(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    await seed.mandate_set(budget_max=20000, spent=5000, reserved=3000, amount_max=10000)
    limits = block(await page(client, sign_in), "limits")
    sentence = " ".join(limits.split())
    assert (
        "agent key ab12cd34… may spend up to 100.00 GEL per purchase and 200.00 GEL in total"
        in sentence
    )
    assert "at Shop A" in sentence
    assert "until 13 Dec 2026, 14:15." in sentence
    assert "Spent 50.00 GEL, reserved 30.00 GEL, left 120.00 GEL of 200.00 GEL." in sentence
    assert 'width="25.0"' in limits and 'x="25.0" y="0" width="15.0"' in limits
    assert "Over by" not in sentence and "Expired" not in sentence
    assert 'id="first-steps"' not in limits


async def test_limit_set_without_budget(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    await Seed(ctx).mandate_set(budget_max=None, spent=1000)
    sentence = " ".join(block(await page(client, sign_in), "limits").split())
    assert "200.00 GEL in total" not in sentence
    assert "with no total limit" in sentence
    assert "Spent 10.00 GEL, reserved 0.00 GEL. No total limit." in sentence


async def test_limit_set_over_budget_and_expired(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    await Seed(ctx).mandate_set(budget_max=10000, spent=9000, reserved=3000, exp_in=-60)
    sentence = " ".join(block(await page(client, sign_in), "limits").split())
    assert "Over by 20.00 GEL (approved exception)." in sentence
    assert "left 0.00 GEL of 100.00 GEL" in sentence
    assert "Expired" in sentence


async def test_waiting_approval_and_proposal_are_calls_to_action(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    set_id = await seed.mandate_set()
    waiting = await seed.request(set_id, "pending_approval", total=25000)
    proposal = await seed.proposal()
    html = await page(client, sign_in)
    approvals = block(html, "approvals")
    assert f'href="/approvals/{waiting}"' in approvals
    assert "Shop A, 250.00 GEL" in approvals
    assert f'href="/limits/{proposal}"' in block(html, "proposals")
    assert html.index('id="approvals"') < html.index('id="limits"') < html.index('id="purchases"')


async def test_expired_approval_is_not_a_call_to_action(
    client: httpx2.AsyncClient, ctx: AppContext, clock: Any, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    await seed.request(await seed.mandate_set(), "pending_approval")
    clock.advance(901)  # the approval's 900 s have passed
    assert 'id="approvals"' not in await page(client, sign_in)


async def test_each_purchase_state_has_its_status_word(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    set_id = await seed.mandate_set()
    card = await seed.card()
    rows = {
        "Allowed, not yet paid": await seed.purchase(set_id, card, token_state="issued", age=9),
        "Paid": await seed.purchase(set_id, card, payment_state="charged", age=8),
        "Waiting for your approval": await seed.request(set_id, "pending_approval", age=7),
        "Refused by you": await seed.request(set_id, "refused", age=6),
        "Blocked": await seed.request(
            set_id,
            "denied",
            deny_code="mandate_scope_mismatch",
            deny_rule="payment.allowed_payees",
            age=5,
        ),
        "Declined by the bank": await seed.purchase(set_id, card, payment_state="declined", age=4),
        "Being confirmed": await seed.purchase(set_id, card, payment_state="needs_review", age=3),
        "Refunded": await seed.purchase(
            set_id, card, payment_state="refunded", refunded=5000, age=2
        ),
        "Partly refunded": await seed.purchase(
            set_id, card, payment_state="charged", refunded=2000, age=1
        ),
    }
    html = await page(client, sign_in)
    for word, request_id in rows.items():
        row = purchase_row(html, request_id)
        assert f">{word}</span>" in row, word
        assert "Shop A" in row and "50.00 GEL" in row
    assert "This shop is not in your limits" in purchase_row(html, rows["Blocked"])
    assert "Refunded 20.00 GEL" in purchase_row(html, rows["Partly refunded"])
    assert "Refunded 50.00 GEL" in purchase_row(html, rows["Refunded"])
    assert "Refunded" not in purchase_row(html, rows["Paid"]).replace(">Paid<", "")
    assert "Simulated" in purchase_row(html, rows["Paid"])
    assert "Simulated" not in purchase_row(html, rows["Refused by you"])
    # newest first
    order = [html.index(f'id="purchase-{rows[w]}"') for w in ("Partly refunded", "Paid")]
    assert order[0] < order[1]


async def test_real_payment_row_shows_flitt_sandbox_ids(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    request_id = await seed.purchase(
        await seed.mandate_set(), await seed.card(), payment_state="charged", simulated=False
    )
    row = purchase_row(await page(client, sign_in), request_id)
    assert "Flitt sandbox, payment 8800" in row and ", reference RRN" in row
    assert "Simulated" not in row


async def test_only_the_last_ten_purchases(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    set_id = await seed.mandate_set()
    ids = [await seed.request(set_id, "refused", age=20 - n) for n in range(12)]
    html = await page(client, sign_in)
    shown = [i for i in ids if f'id="purchase-{i}"' in html]
    assert shown == ids[2:]


async def test_items_and_total_come_from_the_checkout_jwt(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    set_id = await seed.mandate_set()
    hostile = "<script>alert(1)</script>‮evil"
    request_id = await seed.request(
        set_id, "pending_approval", jwt=checkout_jwt(4399, [hostile, "x" * 100])
    )
    html = await page(client, sign_in)
    row = purchase_row(html, request_id)
    assert "43.99 GEL" in row
    assert "<script>alert(1)</script>" not in html
    assert "&lt;script&gt;alert(1)&lt;/script&gt;evil" in row
    assert "‮" not in html
    assert "x" * 79 + "…" in row and "x" * 80 not in row


async def test_blocked_row_shows_no_unverified_items(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    request_id = await seed.request(
        None,
        "denied",
        titles=["Forged title"],
        deny_code="merchant_authorization_invalid",
        shop_id=None,
    )
    row = purchase_row(await page(client, sign_in), request_id)
    assert "Forged title" not in row
    assert "Unknown shop" in row
    assert "Did not match your limits" in row and "merchant_authorization_invalid" in row


async def test_decline_switch_notice(
    client: httpx2.AsyncClient, ctx: AppContext, sign_in: SignIn
) -> None:
    await Seed(ctx).arm_decline()
    assert "The next charge will be declined" in block(await page(client, sign_in), "decline-armed")
