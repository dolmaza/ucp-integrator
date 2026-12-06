"""The check order of `POST /agent/v1/payment-requests` (part 02, section 9), as a table.

Each `CASES` entry changes exactly one thing in an otherwise valid `cs.Purchase` and names
the row that must decide, with HTTP status, code, rule, audit, receipt and whether a
`denied` row is written. `test_removing_a_row_turns_the_table_red` replaces each row
function with a no-op in turn and requires at least one entry to fail.
"""

import sys
from collections.abc import Callable
from dataclasses import dataclass, replace
from pathlib import Path

import pytest

from ap2_mandates import sdjwt
from ap2_mandates.checkout_jwt import checkout_hash
from ap2_mandates.constraints import (
    AgentRecurrence,
    AllowedMerchants,
    AllowedPaymentInstruments,
    Payee,
    PaymentInstrument,
)
from ap2_mandates.keys import kid_of
from flitt_ap2_layer.services import checks
from flitt_ap2_layer.services.checks import (
    Allow,
    CardRow,
    Deny,
    Ledger,
    LiveRequest,
    Outcome,
    Pause,
    evaluate,
)

sys.path.insert(0, str(Path(__file__).parent))
import checks_support as cs  # noqa: E402

AGENT_KID = kid_of(cs.KEYS.agent)
OTHER_AGENT_KID = kid_of(cs.KEYS.other_agent)
VALID = cs.Purchase()


@dataclass(frozen=True)
class Expect:
    row: str
    status: int
    code: str
    rule: str | None
    receipt: bool = True
    writes_row: bool = True


def scope(row: str, rule: str) -> Expect:
    return Expect(row, 403, "mandate_scope_mismatch", rule)


def invalid(row: str, rule: str, *, receipt: bool = True) -> Expect:
    return Expect(row, 403, "mandate_invalid_signature", rule, receipt=receipt)


# Builders that need more than one knob of `Purchase`.


def _other_checkout_jwt() -> str:
    return cs.sign_checkout(
        cs.make_checkout(checkout_id="chk_other"), cs.KEYS.gateways[cs.SHOP_A.id]
    )


def _raw_content(**changes: object) -> dict[str, object]:
    content = cs.closed_content(
        transaction_id="",
        payee=cs.payee_of(cs.SHOP_A),
        amount=cs.AMOUNT,
        currency="GEL",
        card_id=cs.CARD_ID,
        now=cs.NOW,
    )
    return content | changes


def _with_txn(purchase: cs.Purchase, **changes: object) -> cs.Purchase:
    """A hand-made closed content whose `transaction_id` is the real checkout hash."""
    txn = cs.transaction_id_of(purchase.checkout_jwt())
    return purchase.replace(raw_content=_raw_content(**({"transaction_id": txn} | changes)))


def _shop_b_set() -> cs.IssuedSet:
    return cs.issue_set(checkout=cs.checkout_constraints(cs.SHOP_B))


def _payees_b_set() -> cs.IssuedSet:
    return cs.issue_set(payment=cs.payment_constraints(cs.SHOP_B))


def _undisclosed_set() -> cs.IssuedSet:
    issued = cs.DEFAULT_SET
    row = replace(issued.row, open_checkout=cs.drop_disclosures(issued.pair.open_checkout))
    return replace(issued, row=row)


# A buy order: 2 units of tea (either kind) and 1 cup.
BUY_SET = cs.buy_order_set((2, ["tea-01", "tea-02"]), (1, ["cup-01"]))
BUY_LINES = [("tea-01", 1), ("tea-02", 1), ("cup-01", 1)]


def _buy(lines: list[tuple[str, int]], issued: cs.IssuedSet = BUY_SET) -> cs.Purchase:
    return VALID.replace(issued=issued, checkout=cs.buy_checkout(lines))


def _buy_raw(raw_lines: list[dict[str, object]]) -> cs.Purchase:
    checkout = cs.buy_checkout([]) | {"line_items": raw_lines}
    return VALID.replace(issued=BUY_SET, checkout=checkout)


def _buy_undisclosed_set() -> cs.IssuedSet:
    return cs.with_undisclosed(
        BUY_SET, lambda value: isinstance(value, dict) and value.get("id") == "cup-01"
    )


def _payment_instruments_set() -> cs.IssuedSet:
    instrument = PaymentInstrument(id=cs.CARD_ID, type="card")
    return cs.issue_set(
        payment=[*cs.payment_constraints(), AllowedPaymentInstruments(allowed=[instrument])]
    )


def _hop_typ_chain() -> str:
    """A closing hop signed by the agent key with `typ` `jwt` instead of `kb+sd-jwt`."""
    jwt = VALID.checkout_jwt()
    txn = checkout_hash(jwt)
    open_payment = cs.DEFAULT_SET.pair.open_payment
    claims = {"sd_hash": cs.hashing.sd_hash(open_payment), "iat": cs.NOW}
    hop = sdjwt.build_token(
        header={"typ": "jwt"},
        content=_raw_content(transaction_id=txn),
        nested=[],
        key=cs.KEYS.agent,
        claims=claims | {"aud": cs.ISSUER, "nonce": txn},
    )
    return sdjwt.join_chain(open_payment, hop)


def _hop_sd_hash_chain() -> str:
    """A closing hop bound to another presentation (the open checkout)."""
    jwt = VALID.checkout_jwt()
    txn = checkout_hash(jwt)
    hop = sdjwt.build_hop(
        _raw_content(transaction_id=txn),
        [],
        key=cs.KEYS.agent,
        open_presentation=cs.DEFAULT_SET.pair.open_checkout,
        iat=cs.NOW,
        aud=cs.ISSUER,
        nonce=txn,
    )
    return sdjwt.join_chain(cs.DEFAULT_SET.pair.open_payment, hop)


def _chain_of_valid(change: Callable[[str], str]) -> cs.Purchase:
    return VALID.replace(payment_mandate=change(VALID.chain(VALID.checkout_jwt())))


def _recurrence_set() -> cs.IssuedSet:
    return cs.issue_set(
        payment=[*cs.payment_constraints(), AgentRecurrence(frequency="DAILY", max_occurrences=3)]
    )


def _oversized() -> cs.Purchase:
    return VALID.replace(payment_mandate="a" * (64 * 1024 + 1))


def _bad_root_signature() -> cs.Purchase:
    chain = VALID.chain(VALID.checkout_jwt())
    return VALID.replace(
        payment_mandate=cs.other_signature(chain, cs.DEFAULT_SET.pair.open_checkout)
    )


# The table: one entry per deny row (and several ways to fail where the row has several).

type Case = tuple[str, Callable[[], cs.Purchase], Expect]

CASES: list[Case] = [
    (
        "1 not a token",
        lambda: VALID.replace(payment_mandate="not-a-token"),
        invalid("1", "token.format", receipt=False),
    ),
    ("1 chain over 64 KiB", _oversized, invalid("1", "chain.size", receipt=False)),
    (
        "1 one token only",
        lambda: VALID.replace(payment_mandate=cs.DEFAULT_SET.pair.open_payment),
        invalid("1", "chain.tokens", receipt=False),
    ),
    (
        "1 a disclosure nothing references",
        lambda: _chain_of_valid(cs.with_extra_disclosure),
        invalid("1", "token.disclosures", receipt=False),
    ),
    (
        "2 root signed by an unknown consent key",
        lambda: VALID.replace(issued=cs.issue_set(consent=cs.KEYS.other_consent)),
        Expect("2", 403, "agent_missing_key", "root.kid", receipt=False),
    ),
    ("2 root signature fails", _bad_root_signature, invalid("2", "root.signature", receipt=False)),
    (
        "2 root typ not dc+sd-jwt",
        lambda: _chain_of_valid(lambda c: cs.retyped_root(c, "jwt", cs.KEYS.consent)),
        invalid("2", "root.typ", receipt=False),
    ),
    ("3 no mandate set", lambda: VALID.replace(no_mandate_set=True), scope("3", "mandate.unknown")),
    (
        "3 set revoked",
        lambda: VALID.replace(mandate_set=replace(cs.DEFAULT_SET.row, state="revoked")),
        scope("3", "mandate.unknown"),
    ),
    (
        "3 stored digest differs",
        lambda: VALID.replace(
            mandate_set=replace(cs.DEFAULT_SET.row, open_payment_jwt_digest="x" * 43)
        ),
        scope("3", "mandate.unknown"),
    ),
    (
        "4 keyid of another agent",
        lambda: VALID.replace(keyid=OTHER_AGENT_KID),
        invalid("4", "agent.key_mismatch"),
    ),
    (
        "4 set of another agent",
        lambda: VALID.replace(mandate_set=replace(cs.DEFAULT_SET.row, agent_kid=OTHER_AGENT_KID)),
        invalid("4", "agent.key_mismatch"),
    ),
    (
        "5 closed by a different agent key",
        lambda: VALID.replace(closing_key=cs.KEYS.other_agent),
        invalid("5", "hop.signature"),
    ),
    (
        "5 hop typ",
        lambda: VALID.replace(payment_mandate=_hop_typ_chain()),
        invalid("5", "hop.typ"),
    ),
    (
        "5 hop bound to another presentation",
        lambda: VALID.replace(payment_mandate=_hop_sd_hash_chain()),
        invalid("5", "hop.sd_hash"),
    ),
    ("5 hop aud", lambda: VALID.replace(aud="http://elsewhere.test"), invalid("5", "hop.aud")),
    (
        "5 chain for another checkout",
        lambda: VALID.replace(closing_checkout_jwt=_other_checkout_jwt()),
        invalid("5", "hop.nonce"),
    ),
    (
        "6 closed mandate expired",
        lambda: VALID.replace(closed_at=cs.NOW - 1000),
        Expect("6", 403, "mandate_expired", "time.exp"),
    ),
    (
        "6 closed mandate issued in the future",
        lambda: VALID.replace(closed_at=cs.NOW + 1000),
        Expect("6", 403, "mandate_expired", "time.iat"),
    ),
    ("7 closed vct", lambda: _with_txn(VALID, vct="mandate.payment.2"), scope("7", "vct")),
    (
        "8 payee not registered",
        lambda: VALID.replace(payee=Payee(id="shop-z.example", name="Z")),
        scope("8", "payee.unregistered"),
    ),
    (
        "9 checkout signed by another gateway",
        lambda: VALID.replace(gateway_key=cs.KEYS.gateways[cs.SHOP_B.id]),
        Expect("9", 403, "merchant_authorization_invalid", "checkout.kid"),
    ),
    (
        "10 transaction_id",
        lambda: _with_txn(VALID, transaction_id="not-the-hash"),
        scope("10", "transaction_id"),
    ),
    ("11 amount zero", lambda: VALID.replace(amount=0), scope("11", "payment_amount")),
    (
        "11 amount over 10^12",
        lambda: VALID.replace(amount=10**12 + 1),
        scope("11", "payment_amount"),
    ),
    ("11 currency not GEL", lambda: VALID.replace(currency="USD"), scope("11", "payment_amount")),
    (
        "11 currency not the set's",
        lambda: VALID.replace(mandate_set=replace(cs.DEFAULT_SET.row, currency="EUR")),
        scope("11", "payment_amount"),
    ),
    (
        "11 checkout currency differs",
        lambda: VALID.replace(checkout=cs.make_checkout(currency="USD")),
        scope("11", "payment_amount"),
    ),
    (
        "11 checkout total differs",
        lambda: VALID.replace(checkout=cs.make_checkout(amount=cs.AMOUNT + 1)),
        scope("11", "payment_amount"),
    ),
    (
        "11 checkout without total",
        lambda: VALID.replace(
            checkout=cs.make_checkout(totals=[{"type": "subtotal", "amount": cs.AMOUNT}])
        ),
        scope("11", "payment_amount"),
    ),
    (
        "11 checkout total zero",
        lambda: VALID.replace(checkout=cs.make_checkout(totals=[{"type": "total", "amount": 0}])),
        scope("11", "payment_amount"),
    ),
    (
        "11 checkout total missing amount",
        lambda: VALID.replace(checkout=cs.make_checkout(totals=[{"type": "total"}])),
        scope("11", "payment_amount"),
    ),
    (
        "11 two total entries",
        lambda: VALID.replace(
            checkout=cs.make_checkout(
                totals=[{"type": "total", "amount": cs.AMOUNT}, {"type": "total", "amount": 1}]
            )
        ),
        scope("11", "payment_amount"),
    ),
    (
        "12 merchant not allowed",
        lambda: VALID.replace(issued=_shop_b_set()),
        scope("12", "checkout.allowed_merchants"),
    ),
    (
        "12 allowed[] entry undisclosed",
        lambda: VALID.replace(issued=_undisclosed_set()),
        scope("12", "checkout.allowed_merchants"),
    ),
    (
        "12 buy order: an item missing",
        lambda: _buy([("tea-01", 2)]),
        scope("12", "checkout.line_items"),
    ),
    (
        "12 buy order: an extra item",
        lambda: _buy([("tea-01", 2), ("cup-01", 1), ("spoon-01", 1)]),
        scope("12", "checkout.line_items"),
    ),
    (
        "12 buy order: a wrong quantity",
        lambda: _buy([("tea-01", 3), ("cup-01", 1)]),
        scope("12", "checkout.line_items"),
    ),
    (
        "12 buy order: an item not among the acceptable ones",
        lambda: _buy([("tea-01", 2), ("mug-01", 1)]),
        scope("12", "checkout.line_items"),
    ),
    (
        "12 buy order: an undisclosed acceptable item counts as absent",
        lambda: _buy(BUY_LINES, issued=_buy_undisclosed_set()),
        scope("12", "checkout.line_items"),
    ),
    (
        "12 buy order: a line without an item id",
        lambda: _buy_raw([{"id": "li_1", "quantity": 3, "item": {"title": "Tea"}}]),
        scope("12", "checkout.line_items"),
    ),
    (
        "12 buy order: a line quantity of zero",
        lambda: _buy([("tea-01", 2), ("cup-01", 1), ("tea-02", 0)]),
        scope("12", "checkout.line_items"),
    ),
    (
        "13 payee not allowed",
        lambda: VALID.replace(issued=_payees_b_set()),
        scope("13", "payment.allowed_payees"),
    ),
    (
        "14 reference",
        lambda: VALID.replace(
            mandate_set=replace(cs.DEFAULT_SET.row, open_checkout_digest="y" * 43)
        ),
        scope("14", "payment.reference"),
    ),
    (
        "17 no saved card",
        lambda: VALID.replace(card=None),
        Expect("17", 409, "card_not_saved", None, receipt=False, writes_row=False),
    ),
    (
        "17 card not in state saved",
        lambda: VALID.replace(card=CardRow(id=cs.CARD_ID, state="pending")),
        Expect("17", 409, "card_not_saved", None, receipt=False, writes_row=False),
    ),
    (
        "15 instrument not the saved card",
        lambda: VALID.replace(card_id="card_other"),
        scope("15", "payment_instrument"),
    ),
    (
        "16 stage-3 constraint type",
        lambda: VALID.replace(issued=_recurrence_set()),
        scope("16", "payment.agent_recurrence"),
    ),
    (
        "16 stage-3 type of row 15 (allowed_payment_instruments) stays refused",
        lambda: VALID.replace(issued=_payment_instruments_set()),
        scope("16", "payment.allowed_payment_instruments"),
    ),
    (
        "18 replayed transaction_id",
        lambda: VALID.replace(live_request=LiveRequest(id="pr_live", agent_kid=AGENT_KID)),
        Expect("18", 403, "transaction_replayed", None),
    ),
]


def outcome_of(purchase: cs.Purchase) -> Outcome:
    return evaluate(purchase.build())


def matches(outcome: Outcome, expect: Expect) -> bool:
    return (
        isinstance(outcome, Deny)
        and outcome.row == expect.row
        and outcome.status == expect.status
        and outcome.code == expect.code
        and outcome.rule == expect.rule
        and outcome.audit is True
        and outcome.receipt is expect.receipt
        and outcome.writes_row is expect.writes_row
    )


@pytest.mark.parametrize(("name", "build", "expect"), CASES, ids=[c[0] for c in CASES])
def test_row(name: str, build: Callable[[], cs.Purchase], expect: Expect) -> None:
    outcome = outcome_of(build())
    assert isinstance(outcome, Deny), f"{name}: got {outcome.kind}"
    got = (outcome.row, outcome.status, outcome.code, outcome.rule, outcome.receipt)
    assert got == (expect.row, expect.status, expect.code, expect.rule, expect.receipt)
    assert matches(outcome, expect)
    claims = outcome.error_receipt(iss=cs.ISSUER, iat=cs.NOW, payment_id="pr_1")
    assert (claims is not None) is expect.receipt
    if claims is not None:
        assert claims.error == expect.code
        # From row 3 on the chain parsed, so the receipt carries `reference`.
        assert claims.reference is not None or expect.row in {"1", "2"}


def test_every_deny_row_has_a_case() -> None:
    rows = {expect.row for _, _, expect in CASES}
    assert rows == {str(n) for n in range(1, 19)}


# The valid request, pauses, and the deny-over-pause rule.


def test_valid_request_is_allowed() -> None:
    inp = VALID.build()
    outcome = evaluate(inp)
    assert isinstance(outcome, Allow)
    assert outcome.shop == cs.SHOP_A
    assert outcome.card_id == cs.CARD_ID
    assert outcome.amount == cs.AMOUNT
    assert outcome.currency == "GEL"
    assert outcome.mandate_set_id == cs.SET_ID
    assert outcome.transaction_id == cs.transaction_id_of(inp.checkout_jwt)
    assert outcome.checkout["id"] == "chk_test0001"
    facts = outcome.facts
    assert facts.shop_id == cs.SHOP_A.id
    assert facts.checkout_id == "chk_test0001"
    assert facts.closed_payment == inp.payment_mandate
    assert facts.closed_digest == outcome.chain.reference


def test_open_payment_digest_helper_finds_the_set() -> None:
    inp = VALID.build()
    digest = checks.open_payment_jwt_digest_of(inp.payment_mandate)
    assert digest == cs.DEFAULT_SET.row.open_payment_jwt_digest
    assert checks.open_payment_jwt_digest_of("é") is None
    assert checks.transaction_id_of("é") is None


def test_amount_range_alone_pauses() -> None:
    outcome = outcome_of(VALID.replace(amount=cs.AMOUNT_MAX + 1))
    assert isinstance(outcome, Pause)
    assert outcome.broken_limits_json == [
        {"rule": "payment.amount_range", "limit": cs.AMOUNT_MAX, "requested": cs.AMOUNT_MAX + 1}
    ]


def test_budget_alone_pauses_with_spent_and_remaining() -> None:
    ledger = Ledger(spent=15_000, reserved=3_000, budget_max=cs.BUDGET_MAX)
    outcome = outcome_of(VALID.replace(ledger=ledger))
    assert isinstance(outcome, Pause)
    assert outcome.broken_limits_json == [
        {
            "rule": "payment.budget",
            "limit": cs.BUDGET_MAX,
            "requested": cs.AMOUNT,
            "spent": 15_000,
            "remaining": 2_000,
        }
    ]


def test_budget_exactly_reached_is_allowed() -> None:
    ledger = Ledger(spent=cs.BUDGET_MAX - cs.AMOUNT, reserved=0, budget_max=cs.BUDGET_MAX)
    assert isinstance(outcome_of(VALID.replace(ledger=ledger)), Allow)


def test_reserved_counts_towards_the_budget() -> None:
    ledger = Ledger(spent=0, reserved=cs.BUDGET_MAX - cs.AMOUNT + 1, budget_max=cs.BUDGET_MAX)
    assert isinstance(outcome_of(VALID.replace(ledger=ledger)), Pause)


def test_budget_column_tighter_than_the_signed_limit_pauses() -> None:
    ledger = Ledger(spent=0, reserved=0, budget_max=cs.AMOUNT - 1)
    outcome = outcome_of(VALID.replace(ledger=ledger))
    assert isinstance(outcome, Pause)
    assert [b.rule for b in outcome.broken_limits] == ["payment.budget"]


def test_no_budget_means_no_total_limit() -> None:
    issued = cs.issue_set(budget_max=None)
    ledger = Ledger(spent=10**9, reserved=10**9, budget_max=None)
    assert isinstance(outcome_of(VALID.replace(issued=issued, ledger=ledger)), Allow)


def test_two_broken_limits_are_both_listed() -> None:
    amount = cs.AMOUNT_MAX + 1
    ledger = Ledger(spent=cs.BUDGET_MAX, reserved=0, budget_max=cs.BUDGET_MAX)
    outcome = outcome_of(VALID.replace(amount=amount, ledger=ledger))
    assert isinstance(outcome, Pause)
    assert [b.rule for b in outcome.broken_limits] == ["payment.amount_range", "payment.budget"]


PAUSING = {
    "amount": lambda p: p.replace(amount=cs.AMOUNT_MAX + 1),
    "budget": lambda p: p.replace(
        ledger=Ledger(spent=cs.BUDGET_MAX, reserved=0, budget_max=cs.BUDGET_MAX)
    ),
}


@pytest.mark.parametrize("limit", sorted(PAUSING))
@pytest.mark.parametrize(
    ("deny", "row"),
    [
        (lambda p: p.replace(keyid=OTHER_AGENT_KID), "4"),
        (lambda p: p.replace(card=None), "17"),
        (lambda p: p.replace(issued=_payees_b_set()), "13"),
        (lambda p: p.replace(live_request=LiveRequest(id="pr_live", agent_kid=AGENT_KID)), "18"),
    ],
    ids=["row4", "row17", "row13", "row18"],
)
def test_a_deny_always_wins_over_a_pause(
    limit: str, deny: Callable[[cs.Purchase], cs.Purchase], row: str
) -> None:
    pause = PAUSING[limit]
    # Both orders of applying the two changes give the same deny.
    first = outcome_of(deny(pause(VALID)))
    second = outcome_of(pause(deny(VALID)))
    for outcome in (first, second):
        assert isinstance(outcome, Deny)
        assert outcome.row == row


# Named cases of the brief.


def test_replay_by_the_same_agent_names_the_live_request() -> None:
    outcome = outcome_of(VALID.replace(live_request=LiveRequest(id="pr_live", agent_kid=AGENT_KID)))
    assert isinstance(outcome, Deny)
    assert outcome.live_payment_request_id == "pr_live"


def test_replay_by_another_agent_hides_the_live_request() -> None:
    live = LiveRequest(id="pr_live", agent_kid=OTHER_AGENT_KID)
    outcome = outcome_of(VALID.replace(live_request=live))
    assert isinstance(outcome, Deny)
    assert outcome.code == "transaction_replayed"
    assert outcome.live_payment_request_id is None


def test_chain_for_another_shops_checkout_is_denied() -> None:
    """The agent pays shop B (registered, its own gateway) under limits for shop A only."""
    outcome = outcome_of(VALID.replace(shop=cs.SHOP_B))
    assert isinstance(outcome, Deny)
    assert (outcome.row, outcome.rule) == ("12", "checkout.allowed_merchants")


def test_currency_deny_happens_before_the_limit_rows() -> None:
    """A USD payment under GEL limits never reaches the approval page (it would pause on
    `amount_range` and `budget` otherwise)."""
    outcome = outcome_of(VALID.replace(currency="USD"))
    assert isinstance(outcome, Deny)
    assert (outcome.row, outcome.rule, outcome.expected, outcome.received) == (
        "11",
        "payment_amount",
        "GEL",
        "USD",
    )


def test_merchant_allowed_among_several() -> None:
    issued = cs.issue_set(
        checkout=[AllowedMerchants(allowed=[cs.merchant_of(cs.SHOP_B), cs.merchant_of(cs.SHOP_A)])]
    )
    assert isinstance(outcome_of(VALID.replace(issued=issued)), Allow)


def test_deny_facts_hold_what_was_known() -> None:
    outcome = outcome_of(VALID.replace(card_id="card_other"))
    assert isinstance(outcome, Deny)
    assert outcome.facts.mandate_set_id == cs.SET_ID
    assert outcome.facts.shop_id == cs.SHOP_A.id
    assert outcome.facts.amount == cs.AMOUNT
    early = outcome_of(VALID.replace(no_mandate_set=True))
    assert isinstance(early, Deny)
    assert early.facts.mandate_set_id is None
    assert early.facts.shop_id is None


def test_no_message_carries_token_text() -> None:
    for name, build, _ in CASES:
        purchase = build()
        inp = purchase.build()
        outcome = evaluate(inp)
        assert isinstance(outcome, Deny)
        text = " ".join(str(v) for v in (outcome.message, outcome.expected, outcome.received))
        for piece in inp.payment_mandate.replace("~", ".").split("."):
            if len(piece) > 16:
                assert piece not in text, name


def test_gateway_verdict_is_required_for_row_9() -> None:
    inp = replace(VALID.build(), gateway=None)
    with pytest.raises(ValueError, match="row 9"):
        evaluate(inp)


def test_shop_for_gateway_is_none_when_an_earlier_row_denies() -> None:
    assert checks.shop_for_gateway(VALID.replace(no_mandate_set=True).build()) is None
    assert checks.shop_for_gateway(VALID.build()) == cs.SHOP_A


# Order: when two rows fail, the earlier row decides.

PAIRS: list[tuple[str, Callable[[], cs.Purchase], str]] = [
    (
        "3 before 11",
        lambda: VALID.replace(no_mandate_set=True, currency="USD"),
        "3",
    ),
    ("4 before 17", lambda: VALID.replace(keyid=OTHER_AGENT_KID, card=None), "4"),
    (
        "8 before 16",
        lambda: VALID.replace(issued=_recurrence_set(), payee=Payee(id="shop-z.example", name="Z")),
        "8",
    ),
    (
        "13 before 18",
        lambda: VALID.replace(
            issued=_payees_b_set(), live_request=LiveRequest(id="pr_live", agent_kid=AGENT_KID)
        ),
        "13",
    ),
    ("17 before 15 [D2 row 36]", lambda: VALID.replace(card=None, card_id="card_other"), "17"),
    (
        "9 before 11",
        lambda: VALID.replace(gateway_key=cs.KEYS.gateways[cs.SHOP_B.id], currency="USD"),
        "9",
    ),
]


@pytest.mark.parametrize(("name", "build", "row"), PAIRS, ids=[p[0] for p in PAIRS])
def test_earlier_row_wins(name: str, build: Callable[[], cs.Purchase], row: str) -> None:
    outcome = outcome_of(build())
    assert isinstance(outcome, Deny)
    assert outcome.row == row, name


# Each row's check, removed, turns the table red.

ROW_FUNCTIONS = [
    "row_01_chain",
    "row_02_root",
    "row_03_mandate_known",
    "row_04_key_tie",
    "row_05_hop",
    "row_06_times",
    "row_07_claims",
    "row_08_payee",
    "row_09_merchant_authorization",
    "row_10_transaction_id",
    "row_11_amount",
    "row_12_checkout_scope",
    "row_13_allowed_payees",
    "row_14_reference",
    "row_15_instrument",
    "row_16_known_types",
    "row_17_card_saved",
    "row_18_replay",
    "row_19_amount_range",
    "row_20_budget",
]
LIMIT_CASES: list[tuple[Callable[[], cs.Purchase], type[Outcome]]] = [
    (lambda: VALID.replace(amount=cs.AMOUNT_MAX + 1), Pause),
    (
        lambda: VALID.replace(
            ledger=Ledger(spent=cs.BUDGET_MAX, reserved=0, budget_max=cs.BUDGET_MAX)
        ),
        Pause,
    ),
]


def _table_passes() -> bool:
    for _, build, expect in CASES:
        try:
            outcome = outcome_of(build())
        except Exception:  # noqa: BLE001 - a crash is a red table, as intended
            return False
        if not matches(outcome, expect):
            return False
    for build, kind in LIMIT_CASES:
        if not isinstance(outcome_of(build()), kind):
            return False
    return True


def test_table_passes_unchanged() -> None:
    assert _table_passes()


@pytest.mark.parametrize("name", ROW_FUNCTIONS)
def test_removing_a_row_turns_the_table_red(name: str, monkeypatch: pytest.MonkeyPatch) -> None:
    removed: Callable[[object], object] = (
        (lambda st: []) if name in {"row_19_amount_range", "row_20_budget"} else (lambda st: None)
    )
    monkeypatch.setattr(checks, name, removed)
    assert not _table_passes()


# Buy orders (row 12, `checkout.line_items`): the passing cases.

BUY_ALLOWED: list[tuple[str, Callable[[], cs.Purchase]]] = [
    ("one of each acceptable tea and the cup", lambda: _buy(BUY_LINES)),
    ("both units of one acceptable tea", lambda: _buy([("tea-02", 2), ("cup-01", 1)])),
    ("the same item over two lines", lambda: _buy([("cup-01", 1), ("tea-01", 1), ("tea-01", 1)])),
]


@pytest.mark.parametrize("build", [b for _, b in BUY_ALLOWED], ids=[n for n, _ in BUY_ALLOWED])
def test_buy_order_checkout_that_fits_is_allowed(build: Callable[[], cs.Purchase]) -> None:
    assert isinstance(outcome_of(build()), Allow)


def test_buy_order_limits_still_pause() -> None:
    """A fitting buy order over `amount_range` pauses like any purchase."""
    purchase = _buy(BUY_LINES).replace(amount=cs.AMOUNT_MAX + 1)
    purchase = purchase.replace(checkout=cs.buy_checkout(BUY_LINES, amount=cs.AMOUNT_MAX + 1))
    outcome = outcome_of(purchase)
    assert isinstance(outcome, Pause)
    assert [b.rule for b in outcome.broken_limits] == ["payment.amount_range"]


def test_buy_order_deny_has_an_error_receipt_with_the_reference() -> None:
    inp = _buy([("tea-01", 2)]).build()
    outcome = evaluate(inp)
    assert isinstance(outcome, Deny)
    claims = outcome.error_receipt(iss=cs.ISSUER, iat=cs.NOW, payment_id="pr_1")
    assert claims is not None
    assert (claims.error, claims.payment_id) == ("mandate_scope_mismatch", "pr_1")
    assert claims.reference == checks.receipts.chain_reference(inp.payment_mandate)
    assert outcome.facts.shop_id == cs.SHOP_A.id and outcome.facts.mandate_set_id == cs.SET_ID


BUY_PAIRS: list[tuple[str, Callable[[], cs.Purchase], str]] = [
    (
        "11 before 12",
        lambda: _buy([("tea-01", 2)]).replace(checkout=cs.buy_checkout([("tea-01", 2)], amount=1)),
        "11",
    ),
    ("12 before 17", lambda: _buy([("tea-01", 2)]).replace(card=None), "12"),
    (
        "12 before 18",
        lambda: _buy([("tea-01", 2)]).replace(
            live_request=LiveRequest(id="pr_live", agent_kid=AGENT_KID)
        ),
        "12",
    ),
]


@pytest.mark.parametrize(("name", "build", "row"), BUY_PAIRS, ids=[p[0] for p in BUY_PAIRS])
def test_buy_order_earlier_row_wins(name: str, build: Callable[[], cs.Purchase], row: str) -> None:
    outcome = outcome_of(build())
    assert isinstance(outcome, Deny)
    assert outcome.row == row, name
