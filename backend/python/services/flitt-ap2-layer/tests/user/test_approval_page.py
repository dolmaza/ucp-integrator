"""The approval page `/approvals/{id}` (T19): each state, the session and CSRF rules, Yes
and No, a second press, expiry, the re-checks, ten presses at once, escaping.

Rows are seeded with `home_support.Seed` (the frozen schema written directly). After every
test the ledger invariant holds: `reserved` equals the issued tokens plus `charging` and
`needs_review` payments, and `spent` equals the charged amounts.
"""

import asyncio
import json
import re
from collections.abc import AsyncIterator, Awaitable, Callable
from typing import Any

import httpx2
import pytest
from sqlalchemy import func, select, update

from ap2_mandates import keys, verify
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import (
    audit_log,
    cards,
    mandate_sets,
    payment_requests,
    payment_tokens,
    payments,
)
from flitt_ap2_layer.services import approvals

from .home_support import AGENT_KID, Seed

pytestmark = pytest.mark.anyio

SignIn = Callable[..., Awaitable[str]]
BROKEN = [{"rule": "payment.amount_range", "limit": 10000, "requested": 15000}]


# Ledger invariant after every test.


async def _sum(conn: Any, stmt: Any) -> int:
    return int((await conn.execute(stmt)).scalar_one())


async def assert_ledger(ctx: AppContext) -> None:
    async with ctx.engines.read.connect() as conn:
        for ms in (await conn.execute(select(mandate_sets))).all():
            issued = await _sum(
                conn,
                select(func.coalesce(func.sum(payment_tokens.c.amount), 0))
                .join(
                    payment_requests, payment_requests.c.id == payment_tokens.c.payment_request_id
                )
                .where(payment_requests.c.mandate_set_id == ms.id)
                .where(payment_tokens.c.state == "issued"),
            )
            open_ = await _sum(
                conn,
                select(func.coalesce(func.sum(payments.c.amount), 0))
                .where(payments.c.mandate_set_id == ms.id)
                .where(payments.c.state.in_(("charging", "needs_review"))),
            )
            charged = await _sum(
                conn,
                select(func.coalesce(func.sum(payments.c.amount), 0))
                .where(payments.c.mandate_set_id == ms.id)
                .where(payments.c.state.in_(("charged", "refunded"))),
            )
            assert ms.reserved == issued + open_, (ms.id, ms.reserved, issued, open_)
            assert ms.spent == charged, (ms.id, ms.spent, charged)


@pytest.fixture(autouse=True)
async def ledger_invariant(ctx: AppContext) -> AsyncIterator[None]:
    yield
    await assert_ledger(ctx)


# Builders and readers.


class Pending:
    def __init__(self, seed: Seed, set_id: str, card_id: str, request_id: str) -> None:
        self.seed = seed
        self.set_id = set_id
        self.card_id = card_id
        self.id = request_id


async def make_pending(
    ctx: AppContext,
    *,
    total: int = 15000,
    titles: list[str] | None = None,
    broken: list[dict[str, Any]] | None = None,
    **set_options: Any,
) -> Pending:
    seed = Seed(ctx)
    card_id = await seed.card()
    set_id = await seed.mandate_set(**set_options)
    # Rows behind the seeded ledger, so the invariant holds.
    if set_options.get("reserved"):
        await seed.purchase(set_id, card_id, token_state="issued", total=set_options["reserved"])
    if set_options.get("spent"):
        await seed.purchase(set_id, card_id, payment_state="charged", total=set_options["spent"])
    request_id = await seed.request(
        set_id, "pending_approval", total=total, titles=titles or ["Green tea", "Honey"]
    )
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(payment_requests)
            .where(payment_requests.c.id == request_id)
            .values(broken_limits=json.dumps(broken if broken is not None else BROKEN))
        )
    return Pending(seed, set_id, card_id, request_id)


async def request_row(ctx: AppContext, request_id: str) -> Any:
    async with ctx.engines.read.connect() as conn:
        return (
            await conn.execute(select(payment_requests).where(payment_requests.c.id == request_id))
        ).one()


async def tokens_of(ctx: AppContext, request_id: str) -> list[Any]:
    async with ctx.engines.read.connect() as conn:
        return list(
            (
                await conn.execute(
                    select(payment_tokens).where(payment_tokens.c.payment_request_id == request_id)
                )
            ).all()
        )


async def reserved(ctx: AppContext, set_id: str) -> int:
    async with ctx.engines.read.connect() as conn:
        return int(
            (
                await conn.execute(
                    select(mandate_sets.c.reserved).where(mandate_sets.c.id == set_id)
                )
            ).scalar_one()
        )


async def audit_actions(ctx: AppContext, subject: str) -> list[tuple[str, str | None, str | None]]:
    async with ctx.engines.read.connect() as conn:
        rows = await conn.execute(
            select(audit_log.c.actor, audit_log.c.action, audit_log.c.decision)
            .where(audit_log.c.subject == subject)
            .order_by(audit_log.c.seq)
        )
        return [(r.actor, r.action, r.decision) for r in rows]


def section(html: str, section_id: str) -> str:
    found = re.search(rf'<section id="{section_id}">(.*?)</section>', html, re.S)
    assert found is not None, f"no section {section_id}"
    return found.group(1)


def flashes(html: str) -> list[str]:
    """The English line of each flash (a two-language flash shows Georgian first)."""
    lines = re.findall(r'<p class="flash flash-\w+" role="status">(.*?)</p>', html)
    return [
        re.sub(r'^<span lang="ka">.*?</span> <span lang="en" class="en">(.*)</span>$', r"\1", line)
        for line in lines
    ]


async def press(
    client: httpx2.AsyncClient, csrf: str, request_id: str, decision: str
) -> httpx2.Response:
    return await client.post(
        f"/approvals/{request_id}", data={"csrf_token": csrf, "decision": decision}
    )


async def press_and_follow(
    client: httpx2.AsyncClient, csrf: str, request_id: str, decision: str
) -> str:
    answer = await press(client, csrf, request_id, decision)
    assert answer.status_code == 303, answer.text
    assert answer.headers["location"] == f"/approvals/{request_id}"
    page = await client.get(f"/approvals/{request_id}")
    assert page.status_code == 200
    return page.text


REFRESH = '<meta http-equiv="refresh" content="2">'


# Session and CSRF.


async def test_without_a_session_get_redirects_and_post_is_refused(
    ctx: AppContext, client: httpx2.AsyncClient
) -> None:
    pending = await make_pending(ctx)
    answer = await client.get(f"/approvals/{pending.id}")
    assert answer.status_code == 303
    assert answer.headers["location"] == f"/login?next=%2Fapprovals%2F{pending.id}"
    posted = await client.post(f"/approvals/{pending.id}", data={"decision": "approve"})
    assert posted.status_code == 401
    assert "Sign in" in posted.text
    assert (await request_row(ctx, pending.id)).state == "pending_approval"
    assert await tokens_of(ctx, pending.id) == []


async def test_wrong_csrf_is_refused_and_changes_nothing(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx)
    await sign_in(client)
    for data in ({"decision": "approve"}, {"decision": "approve", "csrf_token": "wrong"}):
        answer = await client.post(f"/approvals/{pending.id}", data=data)
        assert answer.status_code == 403
    assert (await request_row(ctx, pending.id)).state == "pending_approval"
    assert await tokens_of(ctx, pending.id) == []
    assert await reserved(ctx, pending.set_id) == 0


async def test_unknown_and_denied_requests_have_no_page(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    csrf = await sign_in(client)
    seed = Seed(ctx)
    set_id = await seed.mandate_set()
    denied = await seed.request(set_id, "denied", deny_code="mandate_scope_mismatch")
    for request_id in ("pr_nope", denied):
        assert (await client.get(f"/approvals/{request_id}")).status_code == 404
        assert (await press(client, csrf, request_id, "approve")).status_code == 404
    assert (await request_row(ctx, denied)).state == "denied"


# The pending page.


async def test_pending_page_shows_the_signed_purchase_and_the_broken_limits(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    broken = [
        {"rule": "payment.amount_range", "limit": 10000, "requested": 15000},
        {
            "rule": "payment.budget",
            "limit": 20000,
            "requested": 15000,
            "spent": 8000,
            "remaining": 7000,
        },
    ]
    pending = await make_pending(ctx, broken=broken, spent=8000, reserved=5000)
    await sign_in(client)
    html = (await client.get(f"/approvals/{pending.id}")).text
    assert "Approve one purchase over your limits?" in html
    assert REFRESH not in html
    purchase = section(html, "purchase")
    assert "Shop A" in purchase
    assert "1 &times; Green tea" in purchase and "1 &times; Honey" in purchase
    assert "150.00 GEL" in purchase
    assert f"agent key {AGENT_KID[:8]}…" in purchase
    assert AGENT_KID not in html
    limits = section(html, "broken-limits")
    assert "This purchase is 150.00 GEL, over your limit of 100.00 GEL per purchase." in limits
    assert "This takes you 80.00 GEL over your budget of 200.00 GEL" in limits
    assert "Left in your budget now: 70.00 GEL of 200.00 GEL" in limits
    assert "Approval covers this purchase only. Your limits do not change." in html
    assert "Answer by 6 Dec 2026, 14:30." in html  # 10:15Z + 900 s in Asia/Tbilisi
    assert "WAITING FOR YOUR APPROVAL" in html.upper()
    assert 'name="decision" value="approve">Approve this one purchase</button>' in html
    assert 'name="decision" value="refuse">Refuse</button>' in html
    assert 'id="blockers"' not in html


async def test_items_come_from_the_checkout_and_html_is_escaped(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx, titles=['<script>alert("x")</script><b>Tea</b>'])
    await sign_in(client)
    html = (await client.get(f"/approvals/{pending.id}")).text
    assert "<script>alert" not in html
    assert "<b>Tea</b>" not in html
    assert "&lt;script&gt;alert(" in html
    assert "&lt;b&gt;Tea&lt;/b&gt;" in html


async def test_no_budget_says_no_total_limit(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx, budget_max=None)
    await sign_in(client)
    html = (await client.get(f"/approvals/{pending.id}")).text
    assert "No total limit." in section(html, "broken-limits")


# Yes.


async def test_approve_issues_one_token_and_reserves_past_the_budget(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx, total=15000, spent=0, reserved=10000)
    csrf = await sign_in(client)
    now = ctx.clock()
    html = await press_and_follow(client, csrf, pending.id, "approve")
    assert flashes(html) == ["Approved. Your agent can now pay for this one purchase."]
    assert REFRESH in html  # not final until the payment is
    assert "Approved, not yet paid" in section(html, "approval-approved")
    assert '<form method="post" action="/approvals/' not in html

    row = await request_row(ctx, pending.id)
    assert (row.state, row.live, row.decided_at) == ("approved", 1, now)
    assert row.approval_mandate is not None
    [token] = await tokens_of(ctx, pending.id)
    assert token.state == "issued"
    assert token.card_id == pending.card_id
    assert (token.amount, token.currency, token.shop_id) == (15000, "GEL", row.shop_id)
    assert token.transaction_id == row.transaction_id
    assert (token.issued_at, token.expires_at) == (now, now + 600)
    assert token.token_clear is not None and token.token_clear.startswith("ap2t_")
    # Reserved without the budget condition: 100.00 + 150.00 on a 200.00 budget.
    assert await reserved(ctx, pending.set_id) == 25000
    assert await audit_actions(ctx, pending.id) == [
        ("user", "payment_request_approved", "approved")
    ]

    # The approval mandate: consent-signed, closed over this request and the saved card.
    chain = verify.verify_chain(
        row.approval_mandate,
        root_keys={ctx.keys.consent_kid: keys.public_jwk(ctx.keys.consent)},
        own_root_kids={ctx.keys.consent_kid},
        kind="payment",
        expected_aud=None,
        expected_nonce=None,
        now=now,
    )
    content = chain.closed_content
    assert chain.root_kid == ctx.keys.consent_kid
    assert content.transaction_id == row.transaction_id
    assert (content.payment_amount.amount, content.payment_amount.currency) == (15000, "GEL")
    assert (content.payee.id, content.payee.name) == (row.shop_id, "Shop A")
    assert content.payment_instrument.id == pending.card_id
    assert content.exp == now + 600
    assert chain.final_presentation == row.approval_mandate  # stored exactly as signed

    # Charged: the page is final and stops refreshing.
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(payment_tokens)
            .where(payment_tokens.c.id == token.id)
            .values(state="redeemed", token_clear=None, ended_at=now)
        )
        await conn.execute(
            update(mandate_sets)
            .where(mandate_sets.c.id == pending.set_id)
            .values(reserved=mandate_sets.c.reserved - 15000, spent=mandate_sets.c.spent + 15000)
        )
    await pending.seed.payment(
        pending.id, pending.set_id, token.id, pending.card_id, "charged", amount=15000
    )
    html = (await client.get(f"/approvals/{pending.id}")).text
    assert REFRESH not in html
    assert "Now: Paid." in section(html, "approval-approved")


async def test_second_press_changes_nothing(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx)
    csrf = await sign_in(client)
    await press_and_follow(client, csrf, pending.id, "approve")
    again = await press_and_follow(client, csrf, pending.id, "approve")
    assert flashes(again) == ["This purchase was already decided: approved. Nothing changed."]
    refuse = await press_and_follow(client, csrf, pending.id, "refuse")
    assert flashes(refuse) == ["This purchase was already decided: approved. Nothing changed."]
    assert len(await tokens_of(ctx, pending.id)) == 1
    assert await reserved(ctx, pending.set_id) == 15000
    assert (await request_row(ctx, pending.id)).state == "approved"
    assert await audit_actions(ctx, pending.id) == [
        ("user", "payment_request_approved", "approved")
    ]


async def test_ten_presses_at_once_issue_one_token(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx)
    csrf = await sign_in(client)
    answers = await asyncio.gather(*(press(client, csrf, pending.id, "approve") for _ in range(10)))
    assert [a.status_code for a in answers] == [303] * 10
    assert len(await tokens_of(ctx, pending.id)) == 1
    assert await reserved(ctx, pending.set_id) == 15000
    assert await audit_actions(ctx, pending.id) == [
        ("user", "payment_request_approved", "approved")
    ]


# No.


async def test_refuse_holds_nothing_and_ends_the_request(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx, reserved=3000)
    csrf = await sign_in(client)
    html = await press_and_follow(client, csrf, pending.id, "refuse")
    assert flashes(html) == ["Refused. Nothing was paid."]
    assert "You refused this purchase" in section(html, "approval-refused")
    assert "REFUSED BY YOU" in html.upper()
    assert REFRESH not in html
    row = await request_row(ctx, pending.id)
    assert (row.state, row.live, row.message) == ("refused", 0, "refused_by_user")
    assert await tokens_of(ctx, pending.id) == []
    assert await reserved(ctx, pending.set_id) == 3000
    assert row.approval_mandate is None
    again = await press_and_follow(client, csrf, pending.id, "approve")
    assert flashes(again) == ["This purchase was already decided: refused. Nothing changed."]
    assert await tokens_of(ctx, pending.id) == []
    assert await audit_actions(ctx, pending.id) == [("user", "payment_request_refused", "refused")]


async def test_a_request_the_agent_withdrew_says_so(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx)
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(payment_requests)
            .where(payment_requests.c.id == pending.id)
            .values(state="refused", live=0, message="released_by_agent")
        )
    csrf = await sign_in(client)
    html = (await client.get(f"/approvals/{pending.id}")).text
    assert "Your agent withdrew this request" in section(html, "approval-withdrawn")
    again = await press_and_follow(client, csrf, pending.id, "approve")
    assert flashes(again) == ["This purchase was already decided: refused. Nothing changed."]


# Expiry.


async def test_approve_after_expiry_changes_nothing_and_shows_expired(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn, clock: Any
) -> None:
    pending = await make_pending(ctx)
    csrf = await sign_in(client)
    clock.advance(900)  # approval_expires_at == now: no longer approvable
    html = (await client.get(f"/approvals/{pending.id}")).text
    assert "expired before you answered" in section(html, "approval-expired")
    assert 'value="approve"' not in html
    html = await press_and_follow(client, csrf, pending.id, "approve")
    assert flashes(html) == ["This approval has expired. Nothing changed."]
    assert "EXPIRED UNUSED" in html.upper()
    row = await request_row(ctx, pending.id)
    assert (row.state, row.live, row.message) == ("refused", 0, "approval_expired")
    assert await tokens_of(ctx, pending.id) == []
    assert await reserved(ctx, pending.set_id) == 0
    assert await audit_actions(ctx, pending.id) == [("system", "approval_expired", "refused")]
    refuse = await press_and_follow(client, csrf, pending.id, "refuse")
    assert flashes(refuse) == ["This approval has expired. Nothing changed."]


async def test_expire_approvals_moves_only_overdue_requests(ctx: AppContext, clock: Any) -> None:
    old = await make_pending(ctx)
    clock.advance(600)
    young = await old.seed.request(old.set_id, "pending_approval")
    clock.advance(300)
    async with ctx.engines.write.begin() as conn:
        assert await approvals.expire_approvals(conn, clock()) == 1
    assert (await request_row(ctx, old.id)).state == "refused"
    assert (await request_row(ctx, young)).state == "pending_approval"


# Re-checks (R8i, D2 row 43).


async def test_approve_without_a_saved_card_stays_pending_and_says_why(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    pending = await make_pending(ctx)
    async with ctx.engines.write.begin() as conn:
        await conn.execute(update(cards).values(state="expired"))
    csrf = await sign_in(client)
    html = await press_and_follow(client, csrf, pending.id, "approve")
    assert flashes(html) == ["Not approved: no card is saved. Save a card, then approve."]
    blockers = re.search(r'<div id="blockers"[^>]*>(.*?)</div>', html, re.S)
    assert blockers is not None
    assert "No card is saved." in blockers.group(1)
    assert "/card?next=%2Fapprovals%2F" in blockers.group(1)
    row = await request_row(ctx, pending.id)
    assert (row.state, row.live, row.decided_at, row.approval_mandate) == (
        "pending_approval",
        1,
        None,
        None,
    )
    assert await tokens_of(ctx, pending.id) == []
    assert await reserved(ctx, pending.set_id) == 0
    assert await audit_actions(ctx, pending.id) == []

    # A new card is saved: the same request can now be approved, bound to that card.
    card_id = await pending.seed.card()
    await press_and_follow(client, csrf, pending.id, "approve")
    [token] = await tokens_of(ctx, pending.id)
    assert token.card_id == card_id


@pytest.mark.parametrize(
    ("change", "flash_text"),
    [
        ({"state": "revoked"}, "Not approved: your limits for this agent are no longer active."),
        ({"exp": 0}, "Not approved: your limits for this agent have expired."),
    ],
)
async def test_approve_with_an_inactive_or_expired_set_stays_pending(
    ctx: AppContext,
    client: httpx2.AsyncClient,
    sign_in: SignIn,
    change: dict[str, Any],
    flash_text: str,
) -> None:
    pending = await make_pending(ctx)
    async with ctx.engines.write.begin() as conn:
        await conn.execute(
            update(mandate_sets).where(mandate_sets.c.id == pending.set_id).values(**change)
        )
    csrf = await sign_in(client)
    html = await press_and_follow(client, csrf, pending.id, "approve")
    assert flashes(html) == [flash_text]
    assert 'id="blockers"' in html
    assert (await request_row(ctx, pending.id)).state == "pending_approval"
    assert await tokens_of(ctx, pending.id) == []
    assert await reserved(ctx, pending.set_id) == 0


async def test_checkout_without_items_shows_amount_unknown(
    ctx: AppContext, client: httpx2.AsyncClient, sign_in: SignIn
) -> None:
    seed = Seed(ctx)
    set_id = await seed.mandate_set()
    request_id = await seed.request(set_id, "pending_approval", jwt="not-a-jwt")
    await sign_in(client)
    html = (await client.get(f"/approvals/{request_id}")).text
    assert "amount unknown" in section(html, "purchase")
