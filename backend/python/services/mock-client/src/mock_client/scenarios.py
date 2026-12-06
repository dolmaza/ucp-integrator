"""Scenarios: each is a function over a `World` holding the three actors.

`run_scenario` is the one entry point, for the CLI and for the end-to-end tests, which
pass clients bound to the layer's app and to the stand-in gateway's app. A new scenario
(T26) is a short function built from the helpers below, added to `SCENARIOS`.
"""

import uuid
from collections.abc import Awaitable, Callable
from dataclasses import dataclass, field
from typing import Any, TextIO

import httpx2

from ap2_mandates import keys
from mock_client import output
from mock_client.agent import (
    Answer,
    Limits,
    MockAgent,
    Purchase,
    Shop,
    checkout_total,
    real_clock,
)
from mock_client.output import StepFailed, Steps, money, short
from mock_client.settings import SHOP_A, SHOP_B, Settings
from mock_client.shop import ChargeOutcome, MockShop
from mock_client.user import Person


@dataclass
class World:
    """The three actors and what a scenario has learned so far.

    `person` is None without `--auto-approve`: the human steps are then left to a person
    in the browser, and the client polls [P11]. `demo` is the demo session in every run:
    it reads `/audit` at the end of each scenario and arms the decline switch on `/demo`
    (D4 row 24)."""

    settings: Settings
    steps: Steps
    agent: MockAgent
    shops: dict[str, MockShop]
    person: Person | None
    demo: Person
    shop_list: dict[str, Shop] = field(default_factory=dict)
    budget: int | None = None
    spent: int = 0
    receipts: int = 0


@dataclass(frozen=True, slots=True)
class Payment:
    """A payment request that got a token (201, or 202 then approved). `broken_limits`
    holds the rules of the 202, empty for a 201."""

    payment_request_id: str
    token: str
    broken_limits: tuple[str, ...] = ()


@dataclass(frozen=True, slots=True)
class Scenario:
    description: str
    run: Callable[[World], Awaitable[None]]


# Helpers shared by the scenarios.


async def list_shops(w: World) -> dict[str, Shop]:
    with w.steps.step("agent to layer", "list shops") as s:
        w.shop_list = {shop.id: shop for shop in await w.agent.list_shops()}
        s.result = f"{len(w.shop_list)} shops: {', '.join(x.name for x in w.shop_list.values())}"
    return w.shop_list


async def set_limits(
    w: World, *, amount_max: int, budget_max: int | None, shop_ids: list[str]
) -> Limits:
    """Propose limits, have them allowed (by the person, or by `--auto-approve`), and
    wait until the layer confirms them."""
    names = " and ".join(w.shop_list[i].name if i in w.shop_list else i for i in shop_ids)
    total = f" and {money(budget_max)} in total" if budget_max is not None else ""
    what = f"propose limits, up to {money(amount_max)} per purchase{total} at {names}"
    with w.steps.step("agent to layer", what) as s:
        proposal = await w.agent.propose(
            amount_max=amount_max, budget_max=budget_max, shop_ids=shop_ids
        )
        s.result = "proposed"
    w.budget = budget_max
    if w.person is None:
        w.steps.say(
            f"Open {proposal.confirm_url} and decide; the page shows {short(w.agent.keyid)} "
            "as the agent key (or run again with --auto-approve)"
        )
    else:
        with w.steps.step("person to layer", "sign in and allow the limits") as s:
            await w.person.allow_limits(proposal.confirm_url)
            s.result = "allowed"
    with w.steps.step("agent to layer", "wait for the limits") as s:
        limits = await w.agent.wait_for_limits(
            proposal, poll_seconds=w.settings.poll_interval_seconds
        )
        s.result = f"confirmed, card {limits.instrument.description or limits.instrument.id}"
    return limits


async def checkout(w: World, limits: Limits, shop_id: str, lines: list[dict[str, Any]]) -> Purchase:
    """Get a checkout from the stand-in gateway and close both mandates for it."""
    shop = w.shop_list[shop_id]
    with w.steps.step("agent to gateway", f"create a checkout at {shop.name}") as s:
        created = await w.agent.create_checkout(shop, lines)
        count = sum(int(line["quantity"]) for line in lines)
        s.result = f"{money(checkout_total(created))}, {count} item{'s' if count != 1 else ''}"
    with w.steps.step("agent", "close the checkout and payment mandates") as s:
        purchase = w.agent.close(limits, shop, created)
        s.result = f"checkout hash {short(purchase.transaction_id)}"
    return purchase


async def request_payment(w: World, purchase: Purchase) -> Payment:
    """`POST /payment-requests` and its three answers: 201 token; 202 wait for the
    person (or approve with `--auto-approve`); 403 deny, a failed step."""
    what = f"request payment, {money(purchase.amount, purchase.currency)} at {purchase.shop.name}"
    with w.steps.step("agent to layer", what) as s:
        answer = await w.agent.request_payment(purchase)
        body = answer.body
        if answer.status_code == 201:
            s.result = f"allowed, token issued ({short(body['token'])})"
            return Payment(body["payment_request_id"], body["token"])
        if answer.status_code != 202:
            error = body.get("error")
            message = f"{output.BLOCKED}: HTTP {answer.status_code}"
            if isinstance(error, dict):
                raise StepFailed.from_error(message, error, answer.request_id)
            raise StepFailed(message, request_id=answer.request_id)
        broken = tuple(str(limit.get("rule")) for limit in body.get("broken_limits", []))
        s.result = f"{output.WAITING_APPROVAL.lower()}, broken: {', '.join(broken)}"
    pending_id = body["payment_request_id"]
    if w.person is None:
        w.steps.say(f"Open {body['approval_url']} and decide (or run again with --auto-approve)")
    else:
        with w.steps.step("person to layer", "approve the purchase") as s:
            await w.person.approve(body["approval_url"])
            s.result = "approved"
    with w.steps.step("agent to layer", "wait for the approval") as s:
        data = await w.agent.wait_for_approval(
            pending_id, body["approval_expires_at"], poll_seconds=w.settings.poll_interval_seconds
        )
        if data.get("status") != "approved" or not data.get("token"):
            raise StepFailed(f"the purchase is {status_word(data)}")
        s.result = f"approved, token issued ({short(data['token'])})"
    return Payment(pending_id, data["token"], broken)


async def charge(w: World, purchase: Purchase, payment: Payment) -> ChargeOutcome:
    """The shop charges the token (the stand-in gateway's complete_checkout would pass it
    the token and the checkout hash), then verifies the receipt."""
    shop = w.shops[purchase.shop.id]
    amount = money(purchase.amount, purchase.currency)
    with w.steps.step(
        f"{purchase.shop.name} to layer", f"charge {amount} with token {short(payment.token)}"
    ) as s:
        outcome = await shop.charge(
            token=payment.token,
            checkout_hash=purchase.transaction_id,
            amount=purchase.amount,
            currency=purchase.currency,
            order_ref=f"order-{uuid.uuid4().hex[:8]}",
        )
        if outcome.kind != "paid":
            raise outcome.failure("charge")
        s.result = output.PAID + (" (simulated)" if outcome.simulated else "")
    with w.steps.step(purchase.shop.name, "verify the receipt under the layer's keys") as s:
        if outcome.receipt is None or outcome.payment_id is None:
            raise StepFailed("the paid answer carries no receipt")
        await shop.verify_receipt(outcome.receipt, payment_id=outcome.payment_id)
        s.result = "verified"
    w.spent += purchase.amount
    w.receipts += 1
    return outcome


async def read_result(w: World, payment: Payment, expected: str) -> None:
    with w.steps.step("agent to layer", "read the payment request") as s:
        data = await w.agent.read_payment_request(payment.payment_request_id)
        word = status_word(data)
        if word != expected:
            raise StepFailed(f"expected {expected}, read {word}")
        s.result = word


async def read_audit(w: World) -> None:
    """The last step of every scenario: `/audit` shows "chain verified: yes" [N15(h)]."""
    with w.steps.step("person to layer", "read the audit log") as s:
        if not await w.demo.read_audit():
            raise StepFailed("the audit page does not say the chain is verified")
        s.result = "chain verified: yes"


async def finish(w: World) -> None:
    await read_audit(w)
    summary(w)


def denied(answer: Answer, code: str, rule: str | None) -> str:
    """The result words of an expected deny; StepFailed for any other answer."""
    error = answer.body.get("error")
    if not isinstance(error, dict):
        raise StepFailed(
            f"expected {code}, the layer answered HTTP {answer.status_code}",
            request_id=answer.request_id,
        )
    if (error.get("code"), error.get("rule")) != (code, rule):
        raise StepFailed.from_error(
            f"expected {code} ({rule}), the layer answered HTTP {answer.status_code}",
            error,
            answer.request_id,
        )
    return f"{output.BLOCKED.lower()}: {code}" + (f", rule {rule}" if rule else "")


def expect(condition: bool, message: str) -> None:  # noqa: FBT001 - a plain check
    if not condition:
        raise StepFailed(message)


def summary(w: World) -> None:
    budget = money(w.budget) if w.budget is not None else "no total limit"
    w.steps.line(
        f"Summary: budget {budget}, spent {money(w.spent)}, receipts verified {w.receipts}"
    )


def status_word(data: dict[str, Any]) -> str:
    """The status word [P3] of a payment request read on the agent door
    (CONTRACTS.md 12.2). The agent door shows no refunded amount, so a partly refunded
    payment reads as Paid here."""
    status = data.get("status")
    token_state = data.get("token_state")
    payment = data.get("payment") if isinstance(data.get("payment"), dict) else None
    if status == "denied":
        return output.BLOCKED
    if status == "refused":
        return output.REFUSED_BY_YOU
    if status == "pending_approval":
        return output.WAITING_APPROVAL
    if payment is not None:
        return {
            "charged": output.PAID,
            "refunded": output.REFUNDED,
            "declined": output.DECLINED,
        }.get(str(payment.get("status")), output.BEING_CONFIRMED)
    if token_state in {"expired", "released"}:
        return output.EXPIRED_UNUSED
    if token_state == "redeemed":  # noqa: S105 - a state name
        return output.BEING_CONFIRMED
    return output.APPROVED_NOT_PAID if status == "approved" else output.ALLOWED_NOT_PAID


# Scenarios.

IN_LIMIT_LINES = [{"id": "tea-01", "title": "Georgian tea, 100 g", "price": 4000, "quantity": 2}]


async def in_limit(w: World) -> None:
    """Stage 1: limits allowed once, one in-limit purchase at Shop A, paid, receipt verified."""
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=20000, shop_ids=[SHOP_A, SHOP_B])
    purchase = await checkout(w, limits, SHOP_A, IN_LIMIT_LINES)
    payment = await request_payment(w, purchase)
    await charge(w, purchase, payment)
    await read_result(w, payment, output.PAID)
    await finish(w)


# Stage 2 (T26). Where a scenario must show that budget was not taken or came back, it
# sets a budget of exactly one purchase and shows that the next purchase of that size is
# allowed (201) and not paused (202): the mock client never reads the database (D4 row 20).

ONE_PURCHASE = 8000  # IN_LIMIT_LINES: 2 x 40.00 GEL
SMALL_LINES = [{"id": "honey-01", "title": "Mountain honey, 250 g", "price": 3000, "quantity": 2}]


async def buy(w: World, limits: Limits, shop_id: str = SHOP_A) -> ChargeOutcome:
    """One purchase of IN_LIMIT_LINES that must be allowed, charged and verified."""
    purchase = await checkout(w, limits, shop_id, IN_LIMIT_LINES)
    payment = await request_payment(w, purchase)
    expect(not payment.broken_limits, "the purchase was paused, not allowed")
    outcome = await charge(w, purchase, payment)
    await read_result(w, payment, output.PAID)
    return outcome


async def over_budget_approval(w: World) -> None:
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=5000, shop_ids=[SHOP_A])
    purchase = await checkout(w, limits, SHOP_A, IN_LIMIT_LINES)
    payment = await request_payment(w, purchase)
    expect(
        payment.broken_limits == ("payment.budget",),
        f"expected a pause on payment.budget, got {payment.broken_limits or 'no pause'}",
    )
    await charge(w, purchase, payment)
    await read_result(w, payment, output.PAID)
    await finish(w)


async def wrong_agent_key(w: World) -> None:
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=ONE_PURCHASE, shop_ids=[SHOP_A])
    rogue = MockAgent(keys.generate_es256(), layer=w.agent.layer, gateway=w.agent.gateway)
    with w.steps.step("second agent to layer", "propose its own limits (its key is known)") as s:
        await rogue.propose(amount_max=10000, budget_max=None, shop_ids=[SHOP_A])
        s.result = f"proposed, agent key {short(rogue.keyid)}"
    shop = w.shop_list[SHOP_A]
    with w.steps.step("second agent to gateway", f"create a checkout at {shop.name}") as s:
        created = await rogue.create_checkout(shop, IN_LIMIT_LINES)
        s.result = money(checkout_total(created))
    with w.steps.step(
        "second agent", "close the first agent's payment mandate with its own key"
    ) as s:
        stolen = rogue.close(limits, shop, created)
        s.result = f"checkout hash {short(stolen.transaction_id)}"
    with w.steps.step(
        "second agent to layer", f"request payment, {money(stolen.amount)} at {shop.name}"
    ) as s:
        s.result = denied(
            await rogue.request_payment(stolen), "mandate_invalid_signature", "agent.key_mismatch"
        )
    # Nothing was reserved: the first agent still gets the whole budget for the same checkout.
    with w.steps.step("agent", "close the same checkout with its own key") as s:
        purchase = w.agent.close(limits, shop, created)
        s.result = f"checkout hash {short(purchase.transaction_id)}"
    payment = await request_payment(w, purchase)
    expect(not payment.broken_limits, "the budget was taken by the denied request")
    await charge(w, purchase, payment)
    await read_result(w, payment, output.PAID)
    await finish(w)


async def replay(w: World) -> None:
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=20000, shop_ids=[SHOP_A])
    purchase = await checkout(w, limits, SHOP_A, IN_LIMIT_LINES)
    key = str(uuid.uuid4())
    amount = money(purchase.amount)
    with w.steps.step("agent to layer", f"request payment, {amount}, key {short(key)}") as s:
        first = await w.agent.request_payment(purchase, idempotency_key=key)
        if first.status_code != 201:
            raise StepFailed(f"expected 201, the layer answered HTTP {first.status_code}")
        s.result = f"allowed, token issued ({short(first.body['token'])})"
    with w.steps.step("agent to layer", f"send the same request again, key {short(key)}") as s:
        again = await w.agent.request_payment(purchase, idempotency_key=key)
        expect(
            (again.status_code, again.body) == (first.status_code, first.body),
            f"the same key gave another answer (HTTP {again.status_code})",
        )
        s.result = "the same answer back"
    second_key = str(uuid.uuid4())
    with w.steps.step(
        "agent to layer", f"request the same checkout again, new key {short(second_key)}"
    ) as s:
        replayed = await w.agent.request_payment(purchase, idempotency_key=second_key)
        result = denied(replayed, "transaction_replayed", None)
        live = replayed.body.get("live_payment_request_id")
        expect(
            live == first.body["payment_request_id"],
            "the replay answer does not name the live payment request",
        )
        s.result = f"{result}, live request {short(str(live))}"
    payment = Payment(first.body["payment_request_id"], first.body["token"])
    await charge(w, purchase, payment)
    await read_result(w, payment, output.PAID)
    await finish(w)


async def reused_token(w: World) -> None:
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=20000, shop_ids=[SHOP_A, SHOP_B])
    purchase = await checkout(w, limits, SHOP_A, IN_LIMIT_LINES)
    payment = await request_payment(w, purchase)
    paid = await charge(w, purchase, payment)
    amount = money(purchase.amount)
    order_ref = f"order-{uuid.uuid4().hex[:8]}"
    with w.steps.step("Shop A to layer", f"charge {amount} with the same token again") as s:
        again = await w.shops[SHOP_A].charge(
            token=payment.token,
            checkout_hash=purchase.transaction_id,
            amount=purchase.amount,
            currency=purchase.currency,
            order_ref=order_ref,
        )
        if again.kind != "paid":
            raise again.failure("charge again")
        expect(again.payment_id == paid.payment_id, "a second payment was made")
        s.result = f"the stored payment ({paid.payment_id}), not charged again"
    with w.steps.step("Shop B to layer", f"charge {amount} with Shop A's token") as s:
        stolen = await w.shops[SHOP_B].charge(
            token=payment.token,
            checkout_hash=purchase.transaction_id,
            amount=purchase.amount,
            currency=purchase.currency,
            order_ref=order_ref,
        )
        code = stolen.error.get("code") if stolen.error else None
        if stolen.kind != "failed" or code != "token_wrong_shop":
            raise StepFailed.from_error(
                f"expected token_wrong_shop, got {stolen.kind}",
                stolen.error or {},
                stolen.request_id,
            )
        s.result = "refused: token_wrong_shop"
    await read_result(w, payment, output.PAID)
    await finish(w)


async def decline(w: World) -> None:
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=ONE_PURCHASE, shop_ids=[SHOP_A])
    with w.steps.step("person to layer", "arm the decline switch on /demo") as s:
        await w.demo.arm_decline()
        s.result = "armed for the next charge"
    purchase = await checkout(w, limits, SHOP_A, IN_LIMIT_LINES)
    payment = await request_payment(w, purchase)
    amount = money(purchase.amount)
    with w.steps.step("Shop A to layer", f"charge {amount} with token {short(payment.token)}") as s:
        outcome = await w.shops[SHOP_A].charge(
            token=payment.token,
            checkout_hash=purchase.transaction_id,
            amount=purchase.amount,
            currency=purchase.currency,
            order_ref=f"order-{uuid.uuid4().hex[:8]}",
        )
        code = outcome.error.get("code") if outcome.error else None
        if outcome.kind != "declined" or code != "charge_declined":
            raise StepFailed.from_error(
                f"expected a decline, got {outcome.kind}", outcome.error or {}, outcome.request_id
            )
        s.result = f"{output.DECLINED} ({outcome.decline_reason}); the order is failed"
    await read_result(w, payment, output.DECLINED)
    # The reservation was freed: the next purchase of the whole budget is allowed.
    await buy(w, limits)
    await finish(w)


async def refund(w: World) -> None:
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=ONE_PURCHASE, shop_ids=[SHOP_A])
    paid = await buy(w, limits)
    payment_id = str(paid.payment_id)
    shop = w.shops[SHOP_A]
    for part, words in ((3000, "refund part"), (ONE_PURCHASE - 3000, "refund the rest")):
        with w.steps.step("Shop A to layer", f"{words}, {money(part)}") as s:
            done = await shop.refund(payment_id, part, reason="mock-client refund scenario")
            if done.kind != "done" or done.refund_id is None:
                raise StepFailed.from_error(
                    f"refund: {done.kind}", done.error or {}, done.request_id
                )
            s.result = output.PARTLY_REFUNDED if words == "refund part" else output.REFUNDED
        with w.steps.step("Shop A", "verify the refund record under the layer's keys") as s:
            if done.record is None:
                raise StepFailed("the refund answer carries no record")
            await shop.verify_refund_record(
                done.record, refund_id=done.refund_id, payment_id=payment_id, amount=part
            )
            s.result = "verified"
        w.spent -= part
    with w.steps.step("Shop A to layer", "read the payment") as s:
        data = await shop.read_payment(payment_id)
        expect(
            (data.get("status"), data.get("refunded")) == ("refunded", ONE_PURCHASE),
            f"the payment reads {data.get('status')}, refunded {data.get('refunded')}",
        )
        s.result = f"{output.REFUNDED}, {money(ONE_PURCHASE)}"
    # The budget came back: the next purchase of the whole budget is allowed.
    await buy(w, limits)
    await finish(w)


async def two_shops(w: World) -> None:
    await list_shops(w)
    limits = await set_limits(w, amount_max=10000, budget_max=20000, shop_ids=[SHOP_A, SHOP_B])
    await buy(w, limits, SHOP_A)
    await buy(w, limits, SHOP_B)
    # 160.00 GEL of 200.00 spent across both shops: 60.00 GEL more does not fit.
    purchase = await checkout(w, limits, SHOP_B, SMALL_LINES)
    with w.steps.step(
        "agent to layer", f"request payment, {money(purchase.amount)} at Shop B"
    ) as s:
        answer = await w.agent.request_payment(purchase)
        broken = answer.body.get("broken_limits") or [{}]
        expect(
            answer.status_code == 202
            and broken[0].get("rule") == "payment.budget"
            and broken[0].get("spent") == 2 * ONE_PURCHASE,
            f"expected a pause on the budget with both purchases spent (HTTP {answer.status_code})",
        )
        s.result = (
            f"{output.WAITING_APPROVAL.lower()}: spent {money(broken[0]['spent'])} at both "
            f"shops, {money(broken[0]['remaining'])} left"
        )
    with w.steps.step("agent to layer", "withdraw the request") as s:
        data = await w.agent.release(answer.body["payment_request_id"], "abandoned")
        s.result = status_word(data)
    await finish(w)


SCENARIOS: dict[str, Scenario] = {
    "in-limit": Scenario(
        "propose limits, the person allows them, one in-limit purchase at Shop A is paid "
        "and its receipt verifies",
        in_limit,
    ),
    "over-budget-approval": Scenario(
        "a purchase over a small budget is paused, the person approves it on the page, "
        "Shop A charges it and the receipt verifies",
        over_budget_approval,
    ),
    "wrong-agent-key": Scenario(
        "a second agent key closes the first agent's mandate and is denied; nothing is reserved",
        wrong_agent_key,
    ),
    "replay": Scenario(
        "one checkout requested again with a new key is refused as a replay; the same key "
        "gets the same answer",
        replay,
    ),
    "reused-token": Scenario(
        "the same shop charging the token again gets the stored payment; the other shop is refused",
        reused_token,
    ),
    "decline": Scenario(
        "the decline switch is armed on /demo, the charge is declined, the budget is freed "
        "and the next purchase is paid",
        decline,
    ),
    "refund": Scenario(
        "a paid purchase is refunded in part, then the rest; the records verify and the "
        "budget comes back",
        refund,
    ),
    "two-shops": Scenario(
        "one limit set, one purchase at Shop A and one at Shop B; the budget counts both",
        two_shops,
    ),
}


def build_world(
    *,
    layer_client: httpx2.AsyncClient,
    gateway_client: httpx2.AsyncClient,
    settings: Settings,
    out: TextIO,
    auto_approve: bool = False,
    clock: Callable[[], int] = real_clock,
) -> World:
    agent_key = keys.load_or_create(settings.data_dir / "agent.jwk")
    agent = MockAgent(agent_key, layer=layer_client, gateway=gateway_client, clock=clock)
    shops = {
        shop_id: MockShop(
            shop_id,
            settings.shop_key(shop_id),
            layer=layer_client,
            poll_seconds=settings.poll_interval_seconds,
            hold_timeout_seconds=settings.hold_timeout_seconds,
            charge_timeout_seconds=settings.charge_timeout_seconds,
        )
        for shop_id in (SHOP_A, SHOP_B)
    }
    demo = Person(layer_client, user=settings.demo_user, password=settings.demo_password)
    return World(settings, Steps(out), agent, shops, demo if auto_approve else None, demo)


async def run_scenario(
    name: str,
    *,
    layer_client: httpx2.AsyncClient,
    gateway_client: httpx2.AsyncClient,
    settings: Settings,
    out: TextIO,
    auto_approve: bool = False,
    clock: Callable[[], int] = real_clock,
) -> int:
    """Run one scenario and return the exit status: 0 passed, 1 a step failed.

    `layer_client` must have `base_url` = the layer (every layer call uses a path);
    `gateway_client` reaches the stand-in gateway by the absolute `gateway_url` of
    `GET /agent/v1/shops`. `clock` gives the `now` of the closed mandates (integer
    seconds); pass the layer's clock when it is not the real time. KeyError for an
    unknown `name`.
    """
    scenario = SCENARIOS[name]
    world = build_world(
        layer_client=layer_client,
        gateway_client=gateway_client,
        settings=settings,
        out=out,
        auto_approve=auto_approve,
        clock=clock,
    )
    world.steps.line(f"Scenario {name}: {scenario.description}")
    try:
        await scenario.run(world)
    except StepFailed:
        world.steps.line(f"Scenario {name}: failed")
        return 1
    world.steps.line(f"Scenario {name}: passed")
    return 0
