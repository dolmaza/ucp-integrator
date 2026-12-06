"""Constraint evaluators and drivers (part 04, section 3; part 02, rows 12 to 16, 19 to 21)."""

from typing import Any

import pytest
from pydantic import TypeAdapter

from ap2_mandates import constraints as c
from ap2_mandates.constraints import (
    AcceptableItem,
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    BrokenLimit,
    Budget,
    CheckoutLine,
    LineItemRequirement,
    LineItems,
    Merchant,
    Payee,
    PaymentAmount,
    Reference,
    UnknownConstraint,
)
from ap2_mandates.errors import MANDATE_SCOPE_MISMATCH, Ap2Error
from ap2_mandates.mandates import ClosedPaymentContent, OpenCheckoutContent, OpenPaymentContent

BIG = 10**12
SHOP_A = Merchant(id="mock-gateway-a.localhost", name="Shop A", website="https://a.example")
SHOP_B = Merchant(id="mock-gateway-b.localhost", name="Shop B", website="https://b.example")
PAYEE_A = Payee(id="mock-gateway-a.localhost", name="Shop A")
DIGEST = "open-checkout-digest"
CNF = {"jwk": {"kty": "EC", "crv": "P-256", "x": "x", "y": "y"}}


def denied(rule: str, call: Any, *args: Any, **kwargs: Any) -> None:
    with pytest.raises(Ap2Error) as excinfo:
        call(*args, **kwargs)
    assert (excinfo.value.code, excinfo.value.rule) == (MANDATE_SCOPE_MISMATCH, rule)


def gel(amount: int, currency: str = "GEL") -> PaymentAmount:
    return PaymentAmount(amount=amount, currency=currency)


def open_checkout(*constraints: dict[str, Any]) -> OpenCheckoutContent:
    return OpenCheckoutContent.model_validate(
        {
            "vct": "mandate.checkout.open.1",
            "constraints": list(constraints),
            "cnf": CNF,
            "iat": 1,
            "exp": 2,
        }
    )


def open_payment(*constraints: dict[str, Any]) -> OpenPaymentContent:
    return OpenPaymentContent.model_validate(
        {
            "vct": "mandate.payment.open.1",
            "constraints": list(constraints),
            "cnf": CNF,
            "iat": 1,
            "exp": 2,
        }
    )


def closed(amount: int = 5000, currency: str = "GEL", payee_id: str = SHOP_A.id or "") -> Any:
    return ClosedPaymentContent.model_validate(
        {
            "vct": "mandate.payment.1",
            "transaction_id": "txn",
            "payee": {"id": payee_id, "name": "Shop"},
            "payment_amount": {"amount": amount, "currency": currency},
            "payment_instrument": {"id": "card-1", "type": "card"},
            "iat": 1,
            "exp": 2,
        }
    )


def merchants(*entries: dict[str, Any]) -> dict[str, Any]:
    return {"type": c.CHECKOUT_ALLOWED_MERCHANTS, "allowed": list(entries)}


def payees(*ids: str) -> dict[str, Any]:
    return {
        "type": c.PAYMENT_ALLOWED_PAYEES,
        "allowed": [{"id": i, "name": f"name of {i}"} for i in ids],
    }


def amount_range(max_: int, min_: int | None = None, currency: str = "GEL") -> dict[str, Any]:
    value: dict[str, Any] = {"type": c.PAYMENT_AMOUNT_RANGE, "currency": currency, "max": max_}
    if min_ is not None:
        value["min"] = min_
    return value


def budget(max_: int, currency: str = "GEL") -> dict[str, Any]:
    return {"type": c.PAYMENT_BUDGET, "max": max_, "currency": currency}


def reference(digest: str = DIGEST) -> dict[str, Any]:
    return {"type": c.PAYMENT_REFERENCE, "conditional_transaction_id": digest}


# checkout.allowed_merchants


def test_merchant_passes_on_equal_id() -> None:
    constraint = AllowedMerchants(allowed=[SHOP_B, Merchant(id=SHOP_A.id)])
    assert c.check_allowed_merchants(constraint, SHOP_A) is None


def test_merchant_with_other_id_is_denied_even_when_name_and_website_match() -> None:
    entry = Merchant(id="other.localhost", name=SHOP_A.name, website=SHOP_A.website)
    denied(
        c.CHECKOUT_ALLOWED_MERCHANTS,
        c.check_allowed_merchants,
        AllowedMerchants(allowed=[entry]),
        SHOP_A,
    )


def test_merchant_without_ids_matches_on_name_and_website() -> None:
    ours = Merchant(name="Shop A", website="https://a.example")
    constraint = AllowedMerchants(allowed=[Merchant(name="Shop A", website="https://a.example")])
    assert c.check_allowed_merchants(constraint, ours) is None


@pytest.mark.parametrize(
    "entry",
    [
        Merchant(name="Shop A", website="https://other.example"),
        Merchant(name="Other", website="https://a.example"),
        Merchant(name="Shop A"),
        Merchant(website="https://a.example"),
        Merchant(),
    ],
)
def test_merchant_without_ids_needs_both_name_and_website(entry: Merchant) -> None:
    ours = Merchant(name="Shop A", website="https://a.example")
    denied(
        c.CHECKOUT_ALLOWED_MERCHANTS,
        c.check_allowed_merchants,
        AllowedMerchants(allowed=[entry]),
        ours,
    )


def test_merchant_without_ids_never_matches_on_two_absent_fields() -> None:
    denied(
        c.CHECKOUT_ALLOWED_MERCHANTS,
        c.check_allowed_merchants,
        AllowedMerchants(allowed=[Merchant()]),
        Merchant(),
    )


def test_merchant_fallback_needs_ids_absent_on_both_sides() -> None:
    entry = Merchant(name=SHOP_A.name, website=SHOP_A.website)
    denied(
        c.CHECKOUT_ALLOWED_MERCHANTS,
        c.check_allowed_merchants,
        AllowedMerchants(allowed=[entry]),
        SHOP_A,
    )
    ours = Merchant(name=SHOP_A.name, website=SHOP_A.website)
    denied(
        c.CHECKOUT_ALLOWED_MERCHANTS,
        c.check_allowed_merchants,
        AllowedMerchants(allowed=[SHOP_A]),
        ours,
    )


def test_empty_allowed_merchants_means_no_merchant() -> None:
    denied(
        c.CHECKOUT_ALLOWED_MERCHANTS,
        c.check_allowed_merchants,
        AllowedMerchants(allowed=[]),
        SHOP_A,
    )


def test_undisclosed_merchant_entry_counts_as_absent() -> None:
    # The agent disclosed only shop B's entry; shop A's is not in the resolved list.
    content = open_checkout(merchants(SHOP_B.model_dump()))
    denied(c.CHECKOUT_ALLOWED_MERCHANTS, c.check_open_checkout, content, merchant=SHOP_A, lines=[])
    # An unresolved placeholder that reached the model matches nothing.
    placeholder = open_checkout(merchants({"...": "digest"}))
    denied(
        c.CHECKOUT_ALLOWED_MERCHANTS,
        c.check_open_checkout,
        placeholder,
        merchant=SHOP_A,
        lines=[],
    )


# checkout.line_items


def requirement(rid: str, quantity: int, *item_ids: str) -> LineItemRequirement:
    return LineItemRequirement(
        id=rid,
        quantity=quantity,
        acceptable_items=[AcceptableItem(id=i, title=i) for i in item_ids],
    )


def line(item_id: str, quantity: int) -> CheckoutLine:
    return CheckoutLine(id=item_id, quantity=quantity)


def test_line_items_pass_when_each_requirement_is_met() -> None:
    constraint = LineItems(items=[requirement("r1", 2, "x", "y"), requirement("r2", 1, "z")])
    assert c.check_line_items(constraint, [line("x", 1), line("y", 1), line("z", 1)]) is None


def test_line_items_use_maximum_flow_not_greedy() -> None:
    # Item "a" is acceptable to both; a greedy match giving "a" to r1 leaves r2 unmet.
    constraint = LineItems(items=[requirement("r1", 1, "a", "b"), requirement("r2", 1, "a")])
    assert c.check_line_items(constraint, [line("b", 1), line("a", 1)]) is None


def test_line_items_same_item_split_over_requirements() -> None:
    constraint = LineItems(items=[requirement("r1", 2, "a"), requirement("r2", 3, "a", "b")])
    assert c.check_line_items(constraint, [line("a", 4), line("b", 1)]) is None


@pytest.mark.parametrize(
    "lines",
    [
        [line("x", 1)],  # too few units
        [line("x", 3)],  # one unit over the requirement
        [line("x", 2), line("other", 1)],  # an item no requirement takes
        [line("other", 2)],  # wrong item
        [],  # nothing bought
    ],
)
def test_line_items_denied(lines: list[CheckoutLine]) -> None:
    constraint = LineItems(items=[requirement("r1", 2, "x")])
    denied(c.CHECKOUT_LINE_ITEMS, c.check_line_items, constraint, lines)


def test_line_items_two_requirements_cannot_share_one_unit() -> None:
    constraint = LineItems(items=[requirement("r1", 1, "a"), requirement("r2", 1, "a", "b")])
    denied(c.CHECKOUT_LINE_ITEMS, c.check_line_items, constraint, [line("a", 1), line("c", 1)])


def test_line_items_undisclosed_acceptable_item_counts_as_absent() -> None:
    # "y" was acceptable but its entry was not disclosed: buying "y" is denied.
    constraint = LineItems(items=[requirement("r1", 1, "x")])
    denied(c.CHECKOUT_LINE_ITEMS, c.check_line_items, constraint, [line("y", 1)])


def test_line_items_empty_requirement_list() -> None:
    constraint = LineItems(items=[])
    assert c.check_line_items(constraint, []) is None
    denied(c.CHECKOUT_LINE_ITEMS, c.check_line_items, constraint, [line("x", 1)])


@pytest.mark.parametrize("quantity", [0, -1, c.MAX_LINE_QUANTITY + 1])
def test_line_items_quantity_bounds(quantity: int) -> None:
    denied(
        c.CHECKOUT_LINE_ITEMS,
        c.check_line_items,
        LineItems(items=[requirement("r1", quantity, "x")]),
        [line("x", 1)],
    )
    denied(
        c.CHECKOUT_LINE_ITEMS,
        c.check_line_items,
        LineItems(items=[requirement("r1", 1, "x")]),
        [line("x", quantity)],
    )


def test_line_items_largest_quantity_passes() -> None:
    top = c.MAX_LINE_QUANTITY
    constraint = LineItems(items=[requirement("r1", top, "x")])
    assert c.check_line_items(constraint, [line("x", top)]) is None


def test_line_items_requirement_count_bound() -> None:
    at_bound = [requirement(f"r{i}", 1, f"i{i}") for i in range(c.MAX_LINE_ITEM_REQUIREMENTS)]
    lines = [line(f"i{i}", 1) for i in range(c.MAX_LINE_ITEM_REQUIREMENTS)]
    assert c.check_line_items(LineItems(items=at_bound), lines) is None
    over = [*at_bound, requirement("extra", 1, "e")]
    denied(c.CHECKOUT_LINE_ITEMS, c.check_line_items, LineItems(items=over), [*lines, line("e", 1)])


# payment.allowed_payees


def test_payee_passes_on_equal_id() -> None:
    constraint = AllowedPayees(allowed=[Payee(id="b", name="B"), Payee(id=PAYEE_A.id, name="x")])
    assert c.check_allowed_payees(constraint, PAYEE_A) is None


@pytest.mark.parametrize(
    "allowed",
    [
        [],  # empty list: no payee
        [Payee(id="mock-gateway-b.localhost", name="Shop A")],  # same name, other id
        [Payee(id="MOCK-GATEWAY-A.localhost", name="Shop A")],  # exact match only
        [Payee(id="mock-gateway-a.localhost ", name="Shop A")],
    ],
)
def test_payee_denied(allowed: list[Payee]) -> None:
    denied(
        c.PAYMENT_ALLOWED_PAYEES,
        c.check_allowed_payees,
        AllowedPayees(allowed=allowed),
        PAYEE_A,
    )


# payment.reference


def test_reference_passes_on_equal_digest() -> None:
    assert c.check_reference(Reference(conditional_transaction_id=DIGEST), DIGEST) is None


@pytest.mark.parametrize("digest", ["other", "", DIGEST + "x", "δ"])
def test_reference_denied(digest: str) -> None:
    denied(
        c.PAYMENT_REFERENCE,
        c.check_reference,
        Reference(conditional_transaction_id=digest),
        DIGEST,
    )


# payment.amount_range


@pytest.mark.parametrize(
    ("max_", "min_", "amount"),
    [(10_000, None, 10_000), (10_000, 100, 100), (BIG, None, BIG), (10_000, None, 0)],
)
def test_amount_range_passes(max_: int, min_: int | None, amount: int) -> None:
    constraint = AmountRange(currency="GEL", max=max_, min=min_)
    assert c.amount_range_broken(constraint, gel(amount)) is None


@pytest.mark.parametrize(
    ("max_", "min_", "amount", "expected"),
    [
        (10_000, None, 10_001, BrokenLimit(c.PAYMENT_AMOUNT_RANGE, 10_000, 10_001)),
        (BIG, None, BIG + 1, BrokenLimit(c.PAYMENT_AMOUNT_RANGE, BIG, BIG + 1)),
        (10_000, 100, 99, BrokenLimit(c.PAYMENT_AMOUNT_RANGE, 100, 99)),
        (10_000, 1, 0, BrokenLimit(c.PAYMENT_AMOUNT_RANGE, 1, 0)),
        (10_000, 1, -5, BrokenLimit(c.PAYMENT_AMOUNT_RANGE, 1, -5)),
        (0, None, 1, BrokenLimit(c.PAYMENT_AMOUNT_RANGE, 0, 1)),
    ],
)
def test_amount_range_broken(
    max_: int, min_: int | None, amount: int, expected: BrokenLimit
) -> None:
    constraint = AmountRange(currency="GEL", max=max_, min=min_)
    assert c.amount_range_broken(constraint, gel(amount)) == expected


def test_amount_range_without_min_has_no_lower_bound() -> None:
    # A non-positive amount is the layer's deny (rule payment_amount, D2 rows 31-34).
    assert c.amount_range_broken(AmountRange(currency="GEL", max=10), gel(-5)) is None


def test_amount_range_currency_mismatch() -> None:
    constraint = AmountRange(currency="GEL", max=10_000)
    assert c.amount_range_broken(constraint, gel(1, "USD")) == BrokenLimit(
        c.PAYMENT_AMOUNT_RANGE, "GEL", "USD"
    )
    assert c.amount_range_broken(constraint, gel(1, "gel")) == BrokenLimit(
        c.PAYMENT_AMOUNT_RANGE, "GEL", "gel"
    )


# payment.budget


@pytest.mark.parametrize(
    ("max_", "spent", "reserved", "amount"),
    [
        (20_000, 14_000, 0, 6_000),  # equal to the limit
        (20_000, 10_000, 4_000, 6_000),  # reserved counts
        (20_000, 0, 0, 0),
        (BIG, 0, 0, BIG),
    ],
)
def test_budget_passes(max_: int, spent: int, reserved: int, amount: int) -> None:
    constraint = Budget(max=max_, currency="GEL")
    assert c.budget_broken(constraint, gel(amount), spent=spent, reserved=reserved) is None


@pytest.mark.parametrize(
    ("max_", "spent", "reserved", "amount", "expected"),
    [
        # The part 03 example: limit 20000, requested 8000, spent 14000, remaining 6000.
        (20_000, 14_000, 0, 8_000, BrokenLimit(c.PAYMENT_BUDGET, 20_000, 8_000, 14_000, 6_000)),
        (20_000, 14_000, 0, 6_001, BrokenLimit(c.PAYMENT_BUDGET, 20_000, 6_001, 14_000, 6_000)),
        (20_000, 10_000, 4_000, 6_001, BrokenLimit(c.PAYMENT_BUDGET, 20_000, 6_001, 10_000, 6_000)),
        # Over-committed: remaining never goes below zero.
        (20_000, 15_000, 9_000, 1, BrokenLimit(c.PAYMENT_BUDGET, 20_000, 1, 15_000, 0)),
        (BIG, 0, 0, BIG + 1, BrokenLimit(c.PAYMENT_BUDGET, BIG, BIG + 1, 0, BIG)),
        (0, 0, 0, 1, BrokenLimit(c.PAYMENT_BUDGET, 0, 1, 0, 0)),
    ],
)
def test_budget_broken(
    max_: int, spent: int, reserved: int, amount: int, expected: BrokenLimit
) -> None:
    constraint = Budget(max=max_, currency="GEL")
    assert c.budget_broken(constraint, gel(amount), spent=spent, reserved=reserved) == expected


def test_budget_entry_carries_spent_and_remaining() -> None:
    broken = c.budget_broken(
        Budget(max=20_000, currency="GEL"), gel(8_000), spent=14_000, reserved=0
    )
    assert broken is not None
    assert broken.as_dict() == {
        "rule": "payment.budget",
        "limit": 20_000,
        "requested": 8_000,
        "spent": 14_000,
        "remaining": 6_000,
    }


def test_budget_currency_mismatch() -> None:
    constraint = Budget(max=20_000, currency="GEL")
    assert c.budget_broken(constraint, gel(1, "EUR"), spent=5_000, reserved=1_000) == BrokenLimit(
        c.PAYMENT_BUDGET, "GEL", "EUR", 5_000, 14_000
    )


# Drivers


def test_check_open_checkout_passes_and_runs_line_items() -> None:
    items = {
        "type": c.CHECKOUT_LINE_ITEMS,
        "items": [{"id": "r1", "quantity": 1, "acceptable_items": [{"id": "x", "title": "X"}]}],
    }
    content = open_checkout(merchants(SHOP_A.model_dump()), items)
    assert c.check_open_checkout(content, merchant=SHOP_A, lines=[line("x", 1)]) is None
    denied(
        c.CHECKOUT_LINE_ITEMS, c.check_open_checkout, content, merchant=SHOP_A, lines=[line("y", 1)]
    )


def test_check_open_checkout_skips_unknown_types() -> None:
    content = open_checkout({"type": "checkout.future"}, merchants(SHOP_A.model_dump()))
    assert c.check_open_checkout(content, merchant=SHOP_A, lines=[]) is None


def test_check_open_checkout_every_constraint_must_hold() -> None:
    content = open_checkout(merchants(SHOP_A.model_dump()), merchants(SHOP_B.model_dump()))
    denied(c.CHECKOUT_ALLOWED_MERCHANTS, c.check_open_checkout, content, merchant=SHOP_A, lines=[])


def run_open_payment(content: OpenPaymentContent, payee_id: str = SHOP_A.id or "") -> None:
    c.check_open_payment(
        content,
        closed(payee_id=payee_id),
        open_checkout_digest=DIGEST,
        saved_card_id="card-1",
        now=1,
    )


def test_check_open_payment_passes() -> None:
    content = open_payment(amount_range(1), budget(1), payees(SHOP_A.id or ""), reference())
    assert run_open_payment(content) is None


def test_check_open_payment_payees_before_reference_whatever_the_mandate_order() -> None:
    content = open_payment(reference("wrong"), payees("other"))
    denied(c.PAYMENT_ALLOWED_PAYEES, run_open_payment, content)
    denied(
        c.PAYMENT_REFERENCE,
        run_open_payment,
        open_payment(reference("wrong"), payees(SHOP_A.id or "")),
    )


def test_check_open_payment_ignores_limits_and_unknown_types() -> None:
    content = open_payment(amount_range(1), budget(1), {"type": "payment.future"})
    assert run_open_payment(content) is None


def test_check_open_payment_empty_payee_list_means_no_payee() -> None:
    denied(c.PAYMENT_ALLOWED_PAYEES, run_open_payment, open_payment(payees()))


def test_check_open_payment_undisclosed_payee_counts_as_absent() -> None:
    # Only shop B's entry was disclosed.
    denied(c.PAYMENT_ALLOWED_PAYEES, run_open_payment, open_payment(payees(SHOP_B.id or "")))


def test_known_types_pass() -> None:
    checkout = open_checkout(merchants(SHOP_A.model_dump()))
    payment = open_payment(amount_range(1), budget(1), payees("a"), reference())
    assert c.check_known_types(checkout, payment) is None
    assert c.check_known_types() is None


@pytest.mark.parametrize(
    "constraint",
    [
        {"type": "payment.future_thing", "x": 1},
        {"type": c.CHECKOUT_ALLOWED_MERCHANTS, "allowed": []},  # a checkout type in a payment
        {"type": c.PAYMENT_ALLOWED_PAYMENT_INSTRUMENTS, "allowed": []},
        {"type": c.PAYMENT_ALLOWED_PISPS, "allowed": []},
        {"type": c.PAYMENT_EXECUTION_DATE},
        {"type": c.PAYMENT_AGENT_RECURRENCE, "frequency": "ON_DEMAND"},
    ],
)
def test_unknown_or_stage_3_payment_type_fails_closed(constraint: dict[str, Any]) -> None:
    content = open_payment(payees("a"), constraint)
    denied(constraint["type"], c.check_known_types, content)


def test_unknown_checkout_type_fails_closed() -> None:
    content = open_checkout(merchants(SHOP_A.model_dump()), {"type": c.PAYMENT_BUDGET})
    assert isinstance(content.constraints[1], UnknownConstraint)
    denied(c.PAYMENT_BUDGET, c.check_known_types, content)


def test_known_types_checkout_first() -> None:
    checkout = open_checkout({"type": "checkout.one"})
    payment = open_payment({"type": "payment.two"})
    denied("checkout.one", c.check_known_types, checkout, payment)


def test_unknown_type_parses_as_unknown() -> None:
    adapter: TypeAdapter[Any] = TypeAdapter(c.PaymentConstraint)
    assert isinstance(adapter.validate_python({"type": "nope"}), UnknownConstraint)


def test_broken_limits_none_broken() -> None:
    content = open_payment(amount_range(10_000), budget(20_000), payees("a"), reference())
    assert c.broken_limits(content, closed(5_000), spent=15_000, reserved=0) == []


def test_broken_limits_lists_both_in_mandate_order() -> None:
    content = open_payment(budget(20_000), payees("a"), amount_range(4_000))
    expected = [
        BrokenLimit(c.PAYMENT_BUDGET, 20_000, 5_000, 16_000, 3_000),
        BrokenLimit(c.PAYMENT_AMOUNT_RANGE, 4_000, 5_000),
    ]
    assert c.broken_limits(content, closed(5_000), spent=16_000, reserved=1_000) == expected
    swapped = open_payment(amount_range(4_000), budget(20_000))
    assert c.broken_limits(swapped, closed(5_000), spent=16_000, reserved=1_000) == [
        expected[1],
        expected[0],
    ]


def test_broken_limits_one_broken() -> None:
    content = open_payment(amount_range(10_000), budget(20_000))
    assert c.broken_limits(content, closed(10_001), spent=0, reserved=0) == [
        BrokenLimit(c.PAYMENT_AMOUNT_RANGE, 10_000, 10_001)
    ]


def test_broken_limits_currency_mismatch_lists_both() -> None:
    content = open_payment(amount_range(10_000), budget(20_000))
    assert c.broken_limits(content, closed(1, "USD"), spent=0, reserved=0) == [
        BrokenLimit(c.PAYMENT_AMOUNT_RANGE, "GEL", "USD"),
        BrokenLimit(c.PAYMENT_BUDGET, "GEL", "USD", 0, 20_000),
    ]


def test_broken_limits_without_limit_constraints() -> None:
    assert c.broken_limits(open_payment(payees("a")), closed(BIG), spent=0, reserved=0) == []
