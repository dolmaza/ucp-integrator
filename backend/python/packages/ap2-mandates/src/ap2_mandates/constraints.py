"""Constraint types of open mandates, and their evaluators (part 04, section 3).

The models are the resolved (disclosed) form: an `allowed[]` or `acceptable_items[]`
entry that the presenter did not disclose is simply absent from the list [R8(j)].

Two kinds of evaluator, matching the layer's check order (part 02, section 9):
- deny evaluators (rows 12 to 16) return None on a pass and raise
  `Ap2Error(mandate_scope_mismatch, rule=<constraint type>)` on a failure;
- limit evaluators (rows 19 to 21) never raise; they return a `BrokenLimit` or None,
  so the layer can list every broken limit on the approval page.

Value models shared with the mandate contents (`Merchant`, `Payee`,
`PaymentInstrument`, `Pisp`, `PaymentAmount`) live here so that `mandates` can import
this module without a cycle. Bodies are filled by task T08; signatures are frozen.
"""

from collections.abc import Sequence
from dataclasses import dataclass
from typing import TYPE_CHECKING, Annotated, Any, Final, Literal

from pydantic import BaseModel, ConfigDict, Discriminator, Tag

if TYPE_CHECKING:
    from ap2_mandates.mandates import (
        ClosedPaymentContent,
        OpenCheckoutContent,
        OpenPaymentContent,
    )

# Constraint type names.
CHECKOUT_ALLOWED_MERCHANTS: Final = "checkout.allowed_merchants"
CHECKOUT_LINE_ITEMS: Final = "checkout.line_items"
PAYMENT_AMOUNT_RANGE: Final = "payment.amount_range"
PAYMENT_BUDGET: Final = "payment.budget"
PAYMENT_ALLOWED_PAYEES: Final = "payment.allowed_payees"
PAYMENT_REFERENCE: Final = "payment.reference"
PAYMENT_ALLOWED_PAYMENT_INSTRUMENTS: Final = "payment.allowed_payment_instruments"
PAYMENT_ALLOWED_PISPS: Final = "payment.allowed_pisps"
PAYMENT_EXECUTION_DATE: Final = "payment.execution_date"
PAYMENT_AGENT_RECURRENCE: Final = "payment.agent_recurrence"

CHECKOUT_TYPES: Final = frozenset({CHECKOUT_ALLOWED_MERCHANTS, CHECKOUT_LINE_ITEMS})
PAYMENT_TYPES: Final = frozenset(
    {
        PAYMENT_AMOUNT_RANGE,
        PAYMENT_BUDGET,
        PAYMENT_ALLOWED_PAYEES,
        PAYMENT_REFERENCE,
        PAYMENT_ALLOWED_PAYMENT_INSTRUMENTS,
        PAYMENT_ALLOWED_PISPS,
        PAYMENT_EXECUTION_DATE,
        PAYMENT_AGENT_RECURRENCE,
    }
)
# Types the layer pauses on for approval (rows 19 to 21); every other known type denies.
LIMIT_TYPES: Final = frozenset({PAYMENT_AMOUNT_RANGE, PAYMENT_BUDGET, PAYMENT_AGENT_RECURRENCE})
UNKNOWN_TAG: Final = "unknown"


class _Entry(BaseModel):
    """An entry or value object: strict types, unknown members ignored."""

    model_config = ConfigDict(strict=True, frozen=True, extra="ignore")


class _Constraint(BaseModel):
    """A constraint object: strict types, unknown members refused (fail closed)."""

    model_config = ConfigDict(strict=True, frozen=True, extra="forbid")


# Value models (entries of `allowed[]`, and fields of a closed payment content).


class Merchant(_Entry):
    """An `allowed_merchants` entry, and the merchant a checkout is matched against."""

    id: str | None = None
    name: str | None = None
    website: str | None = None


class AcceptableItem(_Entry):
    """An `acceptable_items[]` entry of a line-item requirement."""

    id: str
    title: str


class LineItemRequirement(_Entry):
    """One `checkout.line_items` requirement: `quantity` of any of `acceptable_items`."""

    id: str
    quantity: int
    acceptable_items: list[AcceptableItem]


class CheckoutLine(_Entry):
    """One line of a checkout as the layer reads it from the verified checkout JWT."""

    id: str
    title: str | None = None
    quantity: int


class Payee(_Entry):
    """An `allowed_payees` entry, and the `payee` of a closed payment content."""

    id: str
    name: str
    website: str | None = None


class PaymentInstrument(_Entry):
    """An `allowed_payment_instruments` entry, and `payment_instrument` of a closed content."""

    id: str
    type: str
    description: str | None = None


class Pisp(_Entry):
    """An `allowed_pisps` entry, and `pisp` of a closed payment content."""

    legal_name: str
    brand_name: str
    domain_name: str


class PaymentAmount(_Entry):
    """`payment_amount` of a closed payment content: integer minor units [part 04, 2.7]."""

    amount: int
    currency: str


# Constraint models.


class AllowedMerchants(_Constraint):
    type: Literal["checkout.allowed_merchants"] = CHECKOUT_ALLOWED_MERCHANTS
    allowed: list[Merchant]


class LineItems(_Constraint):
    type: Literal["checkout.line_items"] = CHECKOUT_LINE_ITEMS
    items: list[LineItemRequirement]


class AmountRange(_Constraint):
    type: Literal["payment.amount_range"] = PAYMENT_AMOUNT_RANGE
    currency: str
    max: int
    min: int | None = None


class Budget(_Constraint):
    type: Literal["payment.budget"] = PAYMENT_BUDGET
    max: int
    currency: str


class AllowedPayees(_Constraint):
    type: Literal["payment.allowed_payees"] = PAYMENT_ALLOWED_PAYEES
    allowed: list[Payee]


class Reference(_Constraint):
    type: Literal["payment.reference"] = PAYMENT_REFERENCE
    conditional_transaction_id: str


class AllowedPaymentInstruments(_Constraint):
    type: Literal["payment.allowed_payment_instruments"] = PAYMENT_ALLOWED_PAYMENT_INSTRUMENTS
    allowed: list[PaymentInstrument]


class AllowedPisps(_Constraint):
    type: Literal["payment.allowed_pisps"] = PAYMENT_ALLOWED_PISPS
    allowed: list[Pisp]


class ExecutionDate(_Constraint):
    """`not_before` and `not_after` are ISO 8601 date-times; either may be absent."""

    type: Literal["payment.execution_date"] = PAYMENT_EXECUTION_DATE
    not_before: str | None = None
    not_after: str | None = None


class AgentRecurrence(_Constraint):
    """`frequency` is an AP2 frequency name (`ON_DEMAND` = the whole life of the set)."""

    type: Literal["payment.agent_recurrence"] = PAYMENT_AGENT_RECURRENCE
    frequency: str
    max_occurrences: int | None = None


class UnknownConstraint(BaseModel):
    """A constraint whose `type` this package does not know in that mandate kind.

    It parses, so that the layer can deny it with rule = its type (row 16), and it is
    never satisfied.
    """

    model_config = ConfigDict(frozen=True, extra="allow")

    type: str


def _tag(known: frozenset[str]) -> Any:
    def tag(value: object) -> str:
        kind = value.get("type") if isinstance(value, dict) else getattr(value, "type", None)
        return kind if isinstance(kind, str) and kind in known else UNKNOWN_TAG

    return tag


type CheckoutConstraint = Annotated[
    Annotated[AllowedMerchants, Tag(CHECKOUT_ALLOWED_MERCHANTS)]
    | Annotated[LineItems, Tag(CHECKOUT_LINE_ITEMS)]
    | Annotated[UnknownConstraint, Tag(UNKNOWN_TAG)],
    Discriminator(_tag(CHECKOUT_TYPES)),
]
"""A constraint of an open checkout mandate; a payment type here is unknown."""

type PaymentConstraint = Annotated[
    Annotated[AmountRange, Tag(PAYMENT_AMOUNT_RANGE)]
    | Annotated[Budget, Tag(PAYMENT_BUDGET)]
    | Annotated[AllowedPayees, Tag(PAYMENT_ALLOWED_PAYEES)]
    | Annotated[Reference, Tag(PAYMENT_REFERENCE)]
    | Annotated[AllowedPaymentInstruments, Tag(PAYMENT_ALLOWED_PAYMENT_INSTRUMENTS)]
    | Annotated[AllowedPisps, Tag(PAYMENT_ALLOWED_PISPS)]
    | Annotated[ExecutionDate, Tag(PAYMENT_EXECUTION_DATE)]
    | Annotated[AgentRecurrence, Tag(PAYMENT_AGENT_RECURRENCE)]
    | Annotated[UnknownConstraint, Tag(UNKNOWN_TAG)],
    Discriminator(_tag(PAYMENT_TYPES)),
]
"""A constraint of an open payment mandate; a checkout type here is unknown."""


@dataclass(frozen=True, slots=True)
class BrokenLimit:
    """One broken limit of rows 19 to 21, listed in the 202 answer and on the approval page.

    `rule` is the constraint type. `limit` is the bound that was crossed (`max` or `min`
    for an amount range, the budget `max`, `max_occurrences`, or the allowed currency
    when the currency differs); `requested` is the value that crossed it. A budget entry
    also carries `spent` and `remaining` [P6].
    """

    rule: str
    limit: int | str
    requested: int | str
    spent: int | None = None
    remaining: int | None = None

    def as_dict(self) -> dict[str, int | str]:
        """Return `{"rule","limit","requested"}`, plus `spent` and `remaining` when set."""
        entry: dict[str, int | str] = {
            "rule": self.rule,
            "limit": self.limit,
            "requested": self.requested,
        }
        if self.spent is not None:
            entry["spent"] = self.spent
        if self.remaining is not None:
            entry["remaining"] = self.remaining
        return entry


# Deny evaluators: return None, or raise Ap2Error(mandate_scope_mismatch, rule=<type>).


def check_allowed_merchants(constraint: AllowedMerchants, merchant: Merchant) -> None:
    """Pass when `merchant.id` equals an `allowed[].id`; where ids are absent on either
    side, when `name` and `website` are both present and equal [N14(1), P0(1)].

    `merchant.id` is the id of the registry entry found through the closed payment
    mandate's `payee.id` [N15(g)]. An empty `allowed` never passes.
    Raises `Ap2Error(mandate_scope_mismatch, "checkout.allowed_merchants")`.
    """
    raise NotImplementedError("T08")


def check_line_items(constraint: LineItems, lines: Sequence[CheckoutLine]) -> None:
    """Pass when every requirement can be met by checkout lines whose `id` is one of its
    `acceptable_items[].id`, each requirement taking `quantity` units, no unit used
    twice: a maximum flow, not a greedy match [M MandateConstraints.cs:70-112].

    Raises `Ap2Error(mandate_scope_mismatch, "checkout.line_items")`.
    """
    raise NotImplementedError("T08")


def check_allowed_payees(constraint: AllowedPayees, payee: Payee) -> None:
    """Pass when `payee.id` equals an `allowed[].id` exactly (row 13).

    Raises `Ap2Error(mandate_scope_mismatch, "payment.allowed_payees")`.
    """
    raise NotImplementedError("T08")


def check_reference(constraint: Reference, open_checkout_digest: str) -> None:
    """Pass when `conditional_transaction_id` equals the set's `open_checkout_digest`,
    the hash of the open checkout token as the layer issued it (row 14) [N14(4)].

    Raises `Ap2Error(mandate_scope_mismatch, "payment.reference")`.
    """
    raise NotImplementedError("T08")


def check_allowed_payment_instruments(
    constraint: AllowedPaymentInstruments, instrument: PaymentInstrument, saved_card_id: str
) -> None:
    """Pass when `instrument.id` is listed in `allowed[]` and equals `saved_card_id` (row 15).

    Raises `Ap2Error(mandate_scope_mismatch, "payment.allowed_payment_instruments")`.
    """
    raise NotImplementedError("T08")


def check_allowed_pisps(constraint: AllowedPisps, pisp: Pisp | None) -> None:
    """Pass when `pisp` is absent, or its `domain_name` equals an `allowed[].domain_name`;
    no certificate check (row 15).

    Raises `Ap2Error(mandate_scope_mismatch, "payment.allowed_pisps")`.
    """
    raise NotImplementedError("T08")


def check_execution_date(constraint: ExecutionDate, execution_date: str | None, now: int) -> None:
    """Pass when `execution_date` is absent (it means `now`) or lies inside
    `[not_before, not_after]`; the bounds and the date are ISO 8601 (row 15). A date that
    does not parse fails.

    Raises `Ap2Error(mandate_scope_mismatch, "payment.execution_date")`.
    """
    raise NotImplementedError("T08")


# Limit evaluators: return a BrokenLimit or None; they never raise.


def amount_range_broken(constraint: AmountRange, amount: PaymentAmount) -> BrokenLimit | None:
    """Broken when the currency differs, `amount > max`, or `amount < min` (row 19).

    Entries: currency `{"limit": <currency>, "requested": <currency>}`; over the maximum
    `{"limit": max, "requested": amount}`; under the minimum `{"limit": min, ...}`.
    """
    raise NotImplementedError("T08")


def budget_broken(
    constraint: Budget, amount: PaymentAmount, *, spent: int, reserved: int
) -> BrokenLimit | None:
    """Broken when the currency differs or `spent + reserved + amount > max` (row 20).

    The entry is `{"rule": "payment.budget", "limit": max, "requested": amount,
    "spent": spent, "remaining": max(0, max - spent - reserved)}`.
    """
    raise NotImplementedError("T08")


def recurrence_period_start(constraint: AgentRecurrence, now: int) -> int | None:
    """Return the epoch second where the current UTC period of `frequency` starts, or None
    for `ON_DEMAND` (the whole life of the set). The layer counts the reserved or
    charged payments of the set since then and passes the count to `recurrence_broken`.
    An unknown frequency returns `now` (so the count is 0 and `recurrence_broken`
    reports it broken: fail closed).
    """
    raise NotImplementedError("T08")


def recurrence_broken(constraint: AgentRecurrence, *, count_in_period: int) -> BrokenLimit | None:
    """Broken when `count_in_period >= max_occurrences` (default 1), or the frequency is
    unknown (row 21). The entry is `{"limit": max_occurrences, "requested": count + 1}`.
    """
    raise NotImplementedError("T08")


# Drivers in the layer's row order.


def constraints_of[T: BaseModel](constraints: Sequence[object], kind: type[T]) -> list[T]:
    """Return the constraints of one model class, in mandate order (pure helper)."""
    return [constraint for constraint in constraints if isinstance(constraint, kind)]


def check_open_checkout(
    content: OpenCheckoutContent, *, merchant: Merchant, lines: Sequence[CheckoutLine]
) -> None:
    """Row 12: run `check_allowed_merchants` and `check_line_items` for every such
    constraint of the open checkout content, in mandate order. Unknown types are
    skipped here and refused by `check_known_types` (row 16).
    """
    raise NotImplementedError("T08")


def check_open_payment(
    content: OpenPaymentContent,
    closed: ClosedPaymentContent,
    *,
    open_checkout_digest: str,
    saved_card_id: str,
    now: int,
) -> None:
    """Rows 13 to 15: the deny evaluators of the open payment content, by type in this
    order whatever the mandate order: `allowed_payees`, `reference`,
    `allowed_payment_instruments`, `allowed_pisps`, `execution_date`. Limit types and
    unknown types are skipped. The first failure raises.
    """
    raise NotImplementedError("T08")


def check_known_types(*contents: OpenCheckoutContent | OpenPaymentContent) -> None:
    """Row 16: raise `Ap2Error(mandate_scope_mismatch, rule=<the type>)` for the first
    `UnknownConstraint` in the given contents (checkout first when both are given).
    """
    raise NotImplementedError("T08")


def broken_limits(
    content: OpenPaymentContent,
    closed: ClosedPaymentContent,
    *,
    spent: int,
    reserved: int,
    recurrence_count: int = 0,
) -> list[BrokenLimit]:
    """Rows 19 to 21: evaluate every `amount_range`, `budget` and `agent_recurrence`
    constraint and return every broken one, in mandate order (empty: nothing broken).

    `recurrence_count` is the count for the period of `recurrence_period_start`; the
    layer issues at most one recurrence constraint per mandate.
    """
    raise NotImplementedError("T08")
