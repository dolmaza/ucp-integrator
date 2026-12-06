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
from mock_client.agent import Limits, MockAgent, Purchase, Shop, checkout_total, real_clock
from mock_client.output import StepFailed, Steps, money, short
from mock_client.settings import SHOP_A, SHOP_B, Settings
from mock_client.shop import ChargeOutcome, MockShop
from mock_client.user import Person


@dataclass
class World:
    """The three actors and what a scenario has learned so far.

    `person` is None without `--auto-approve`: the human steps are then left to a person
    in the browser, and the client polls [P11]."""

    settings: Settings
    steps: Steps
    agent: MockAgent
    shops: dict[str, MockShop]
    person: Person | None
    shop_list: dict[str, Shop] = field(default_factory=dict)
    budget: int | None = None
    spent: int = 0
    receipts: int = 0


@dataclass(frozen=True, slots=True)
class Payment:
    """A payment request that got a token (201, or 202 then approved)."""

    payment_request_id: str
    token: str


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
        s.result = output.WAITING_APPROVAL.lower()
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
    return Payment(pending_id, data["token"])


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
    summary(w)


SCENARIOS: dict[str, Scenario] = {
    "in-limit": Scenario(
        "propose limits, the person allows them, one in-limit purchase at Shop A is paid "
        "and its receipt verifies",
        in_limit,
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
    person = (
        Person(layer_client, user=settings.demo_user, password=settings.demo_password)
        if auto_approve
        else None
    )
    return World(settings, Steps(out), agent, shops, person)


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
