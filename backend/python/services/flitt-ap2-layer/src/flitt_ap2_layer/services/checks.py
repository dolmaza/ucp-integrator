"""The check order of `POST /agent/v1/payment-requests` as pure functions (part 02, section 9).

`evaluate(CheckInput) -> Allow | Pause | Deny` runs rows 1 to 22 in order over state the
caller has already loaded. Nothing here does I/O, reads a clock, opens the database or
calls the network: every value a row needs is a field of `CheckInput`.

Rows 0a to 0c (digest, request signature, body shape and idempotency) belong to the
route (T15b, `api/auth_agent.py`) and are not here: `CheckInput.keyid` is the already
verified request `keyid`.

Order, as part 02 section 9 with the decisions of `00-decisions.md`:
- 1, 2: `verify_root` (2 tokens required on this door);
- 3: the open payment mandate is one we issued (`open_payment_jwt_digest`), set `active`;
- 4: key tie (`cnf.jwk` thumbprint = `keyid`);
- 5, 6, 7: `verify_rest` (`aud` = issuer, `nonce` = hash of the request's checkout JWT);
- 8: `payee.id` is a registered shop;
- 9: the gateway's verdict on the checkout JWT (awaited by the caller, see
  `shop_for_gateway`);
- 10: `transaction_id`;
- 11: amount and currency: 1 to 10^12, `GEL`, the set's and the limits' currency, the
  checkout `currency`, exactly one `total` entry equal to the amount [D2 rows 31-34,
  note "Currency (from T08)"];
- 12: `checkout.allowed_merchants` and `checkout.line_items` (buy orders, T20);
- 13: `payment.allowed_payees`; 14: `payment.reference`;
- 17 before 15 [D2 row 36]: a saved card exists (409, no row, no receipt);
- 15: `payment_instrument.id` is the saved card;
- 16: unknown and stage-3 constraint types [note "Row order (from T08)"];
- 18: replay (a live request for this `transaction_id`);
- 19 to 21: limits, read-only, every broken one listed -> `Pause`;
- 22: `Allow` (the reserve and the token are T15b's).
"""

from collections.abc import Callable, Mapping
from dataclasses import dataclass, field
from typing import Any, Final, Literal

from pydantic import ValidationError

from ap2_mandates import errors, hashing, receipts, sdjwt
from ap2_mandates.checkout_jwt import checkout_hash
from ap2_mandates.constraints import (
    PAYMENT_BUDGET,
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    BrokenLimit,
    Budget,
    CheckoutLine,
    LineItems,
    Merchant,
    Reference,
    amount_range_broken,
    budget_broken,
    check_allowed_merchants,
    check_allowed_payees,
    check_known_types,
    check_line_items,
    check_reference,
    constraints_of,
)
from ap2_mandates.errors import Ap2Error
from ap2_mandates.mandates import OpenCheckoutContent
from ap2_mandates.verify import PaymentChain, PaymentRoot, verify_rest, verify_root
from flitt_ap2_layer.api import error_codes as codes
from flitt_ap2_layer.registry import Registry, Shop

CURRENCY: Final = "GEL"
AMOUNT_MIN: Final = 1
AMOUNT_MAX: Final = 10**12

RULE_MANDATE_UNKNOWN: Final = "mandate.unknown"
RULE_AGENT_KEY_MISMATCH: Final = "agent.key_mismatch"
RULE_PAYEE_UNREGISTERED: Final = "payee.unregistered"
RULE_TRANSACTION_ID: Final = "transaction_id"
RULE_PAYMENT_AMOUNT: Final = "payment_amount"
RULE_PAYMENT_INSTRUMENT: Final = "payment_instrument"

_ROW2_RULES: Final = frozenset(
    {errors.RULE_ROOT_KID, errors.RULE_ROOT_TYP, errors.RULE_ROOT_SIGNATURE}
)
_TWO_TOKENS: Final = 2


# Input record.


@dataclass(frozen=True, slots=True)
class MandateSetRow:
    """The `mandate_sets` row found by `open_payment_jwt_digest` (row 3).

    `open_checkout` is the open checkout presentation as the layer issued it, with every
    disclosure (row 12 reads its constraints). Ledger columns are in `Ledger`.
    """

    id: str
    state: str
    agent_kid: str
    open_checkout: str
    open_checkout_digest: str
    open_payment_jwt_digest: str
    currency: str


@dataclass(frozen=True, slots=True)
class CardRow:
    """The `cards` row in state `saved`, if any (rows 15 and 17)."""

    id: str
    state: str


@dataclass(frozen=True, slots=True)
class Ledger:
    """`mandate_sets.spent`, `reserved`, `budget_max` as read inside the write
    transaction (rows 19 to 21 are read-only) [R1]."""

    spent: int
    reserved: int
    budget_max: int | None


@dataclass(frozen=True, slots=True)
class LiveRequest:
    """The `payment_requests` row with `live=1` for this `transaction_id` (row 18)."""

    id: str
    agent_kid: str


@dataclass(frozen=True, slots=True)
class GatewayVerdict:
    """The caller's awaited result of `registry.verify_checkout(ctx, shop, checkout_jwt)`
    for the shop `shop_for_gateway` returned (row 9): the checkout payload, or the
    package's `Ap2Error(merchant_authorization_invalid, ...)`. `GatewayUnreachable` is the
    caller's 503 and never reaches this module."""

    shop_id: str
    checkout: Mapping[str, Any] | None = None
    error: Ap2Error | None = None


@dataclass(frozen=True, slots=True)
class CheckInput:
    """Everything one decision needs.

    - `keyid`: the verified request signature `keyid` (row 0b passed).
    - `payment_mandate`, `checkout_jwt`: the two body fields, as received.
    - `mandate_set`: the row whose `open_payment_jwt_digest` equals
      `open_payment_jwt_digest_of(payment_mandate)`, or None.
    - `card`: the saved card, or None.
    - `registry`: the shop registry (row 8).
    - `gateway`: the verdict of row 9, or None while only `shop_for_gateway` is asked.
    - `ledger`: the set's ledger numbers.
    - `live_request`: the live row for `transaction_id_of(checkout_jwt)`, or None.
    - `issuer`: `AP2_ISSUER` (the hop `aud`).
    - `consent_keys`: public consent JWKs by `kid` (the root keys of row 2).
    - `now`: epoch seconds.
    """

    keyid: str
    payment_mandate: str
    checkout_jwt: str
    mandate_set: MandateSetRow | None
    card: CardRow | None
    registry: Registry
    gateway: GatewayVerdict | None
    ledger: Ledger
    live_request: LiveRequest | None
    issuer: str
    consent_keys: Mapping[str, Mapping[str, object]]
    now: int


# Outcomes.


@dataclass(frozen=True, slots=True)
class RequestFacts:
    """What was learned before the decision, for the `payment_requests` row: each value is
    None until the row that establishes it has passed. `closed_payment` is the chain as
    received; `closed_digest` (= receipt `reference`) is the hash of its closing token."""

    mandate_set_id: str | None = None
    shop_id: str | None = None
    transaction_id: str | None = None
    checkout_id: str | None = None
    amount: int | None = None
    currency: str | None = None
    closed_payment: str | None = None
    closed_digest: str | None = None


@dataclass(frozen=True, slots=True)
class Allow:
    """Row 22: every check passed. T15b runs the conditional reserve (zero rows: treat as a
    broken budget) and issues the token bound to `card_id`."""

    chain: PaymentChain
    shop: Shop
    checkout: Mapping[str, Any]
    card_id: str
    facts: RequestFacts
    mandate_set_id: str
    transaction_id: str
    amount: int
    currency: str
    kind: Literal["allow"] = "allow"


@dataclass(frozen=True, slots=True)
class Pause:
    """Rows 19 to 21 found broken limits: 202 `pending_approval`, nothing reserved [R1].
    `broken_limits` lists every one; `broken_limits_json` is the wire and column form."""

    chain: PaymentChain
    shop: Shop
    checkout: Mapping[str, Any]
    card_id: str
    facts: RequestFacts
    mandate_set_id: str
    transaction_id: str
    amount: int
    currency: str
    broken_limits: tuple[BrokenLimit, ...]
    kind: Literal["pause"] = "pause"

    @property
    def broken_limits_json(self) -> list[dict[str, int | str]]:
        return [limit.as_dict() for limit in self.broken_limits]


@dataclass(frozen=True, slots=True)
class Deny:
    """A deny row. `writes_row`: a `denied` row with `live=0` is written (all but row 17).
    `receipt`: an error receipt is signed (rows 3 to 18 except 17); build its claims with
    `error_receipt`. `audit` is always true from row 1 on. `live_payment_request_id` is set
    on row 18 when the live row has the same agent key."""

    row: str
    status: int
    code: str
    rule: str | None
    message: str
    facts: RequestFacts
    audit: bool = True
    writes_row: bool = True
    receipt: bool = False
    reference: str | None = None
    expected: str | None = None
    received: str | None = None
    live_payment_request_id: str | None = None
    kind: Literal["deny"] = "deny"

    def error_receipt(self, *, iss: str, iat: int, payment_id: str) -> receipts.ErrorReceipt | None:
        """The claims of the signed error receipt [N14(3), D3 row 29], or None when this
        row signs none. `reference` is left out when no token could be parsed [N15(d)]."""
        if not self.receipt:
            return None
        return receipts.ErrorReceipt(
            iss=iss,
            iat=iat,
            error=self.code,
            error_description=self.message,
            reference=self.reference,
            payment_id=payment_id,
        )


type Outcome = Allow | Pause | Deny


# Helpers for the caller's loads.


def open_payment_jwt_digest_of(payment_mandate: str) -> str | None:
    """The key the caller looks `mandate_sets` up by (row 3); None for non-ASCII text."""
    try:
        return hashing.sd_hash(sdjwt.issuer_jwt(payment_mandate))
    except UnicodeEncodeError:
        return None


def transaction_id_of(checkout_jwt: str) -> str | None:
    """The `transaction_id` of the request (the checkout hash), for the replay lookup and
    the hop nonce; None for non-ASCII text (such a JWT can never verify)."""
    try:
        return checkout_hash(checkout_jwt)
    except UnicodeEncodeError:
        return None


# Running state shared by the row functions.


@dataclass(slots=True)
class _State:
    inp: CheckInput
    transaction_id: str | None = None
    reference: str | None = None
    root: PaymentRoot | None = None
    root_error: Ap2Error | None = None
    chain: PaymentChain | None = None
    rest_error: Ap2Error | None = None
    mandate_set: MandateSetRow | None = None
    shop: Shop | None = None
    checkout: Mapping[str, Any] | None = None
    open_checkout: OpenCheckoutContent | None = None
    card: CardRow | None = None
    broken: list[BrokenLimit] = field(default_factory=list)

    def facts(self) -> RequestFacts:
        chain = self.chain
        amount = chain.closed_content.payment_amount if chain is not None else None
        checkout_id = self.checkout.get("id") if self.checkout is not None else None
        return RequestFacts(
            mandate_set_id=self.mandate_set.id if self.mandate_set is not None else None,
            shop_id=self.shop.id if self.shop is not None else None,
            transaction_id=self.transaction_id,
            checkout_id=checkout_id if isinstance(checkout_id, str) else None,
            amount=amount.amount if amount is not None else None,
            currency=amount.currency if amount is not None else None,
            closed_payment=self.inp.payment_mandate if chain is not None else None,
            closed_digest=chain.reference if chain is not None else None,
        )

    def deny(
        self,
        row: str,
        code: str,
        rule: str | None,
        message: str,
        *,
        expected: str | None = None,
        received: str | None = None,
        live_payment_request_id: str | None = None,
    ) -> Deny:
        """A deny of `row`; receipts from row 3 on, never on row 17 [R8f, Q5]."""
        receipt = row not in {"1", "2", "17"}
        return Deny(
            row=row,
            status=codes.CODES[code].status,
            code=code,
            rule=rule,
            message=message,
            facts=self.facts(),
            writes_row=row != "17",
            receipt=receipt,
            reference=self.reference if receipt else None,
            expected=expected,
            received=received,
            live_payment_request_id=live_payment_request_id,
        )

    def deny_from(self, row: str, error: Ap2Error) -> Deny:
        return self.deny(
            row,
            error.code,
            error.rule,
            error.message,
            expected=error.expected,
            received=error.received,
        )


type _Row = Callable[[_State], Deny | None]


# Rows 1 and 2: verify_root (V1 to V7).


def row_01_chain(st: _State) -> Deny | None:
    """Row 1: chain shape, size, disclosures, no Key Binding; and two tokens on this door."""
    try:
        st.root = verify_root(
            st.inp.payment_mandate,
            root_keys=st.inp.consent_keys,
            own_root_kids=frozenset(st.inp.consent_keys),
            kind="payment",
        )
    except Ap2Error as exc:
        if exc.rule in _ROW2_RULES:
            st.root_error = exc
            return None
        return st.deny_from("1", exc)
    if len(st.root.tokens) != _TWO_TOKENS:
        st.root = None
        return st.deny(
            "1",
            codes.MANDATE_INVALID_SIGNATURE,
            errors.RULE_CHAIN_TOKENS,
            "the payment mandate must be an open mandate and its closing hop (2 tokens)",
        )
    return None


def row_02_root(st: _State) -> Deny | None:
    """Row 2: the root `kid` is a consent key, `typ` `dc+sd-jwt`, the signature verifies."""
    if st.root_error is not None:
        return st.deny_from("2", st.root_error)
    return None


def _root(st: _State) -> PaymentRoot:
    if st.root is None:
        raise RuntimeError("check order broken: no verified root after rows 1 and 2")
    return st.root


# Rows 3 and 4: our mandate, the key tie.


def row_03_mandate_known(st: _State) -> Deny | None:
    """Row 3: the open payment mandate's issuer JWT hash is a stored digest; the set is
    `active`. The set's `exp` is left to row 6 [D2 row 42]."""
    root = _root(st)
    st.reference = receipts.chain_reference(st.inp.payment_mandate)
    found = st.inp.mandate_set
    if found is None or found.open_payment_jwt_digest != root.root_jwt_digest:
        return st.deny(
            "3",
            codes.MANDATE_SCOPE_MISMATCH,
            RULE_MANDATE_UNKNOWN,
            "the open payment mandate is not one this layer issued",
        )
    if found.state != "active":
        return st.deny(
            "3",
            codes.MANDATE_SCOPE_MISMATCH,
            RULE_MANDATE_UNKNOWN,
            "the limits of this open payment mandate are no longer active",
        )
    st.mandate_set = found
    return None


def _set(st: _State) -> MandateSetRow:
    if st.mandate_set is None:
        raise RuntimeError("check order broken: no mandate set after row 3")
    return st.mandate_set


def row_04_key_tie(st: _State) -> Deny | None:
    """Row 4: the open mandate's `cnf.jwk` thumbprint (and the set's agent key) equal the
    request's `keyid`."""
    root = _root(st)
    if root.agent_kid != st.inp.keyid or _set(st).agent_kid != st.inp.keyid:
        return st.deny(
            "4",
            codes.MANDATE_INVALID_SIGNATURE,
            RULE_AGENT_KEY_MISMATCH,
            "the request is not signed by the agent key the open mandate confirms",
        )
    return None


# Rows 5 to 7: verify_rest (V8 to V18).


def _run_rest(st: _State) -> None:
    if st.chain is not None or st.rest_error is not None:
        return
    st.transaction_id = transaction_id_of(st.inp.checkout_jwt)
    try:
        st.chain = verify_rest(
            _root(st),
            expected_aud=st.inp.issuer,
            # A non-ASCII checkout JWT has no hash; "" never equals a hop nonce.
            expected_nonce=st.transaction_id or "",
            now=st.inp.now,
        )
    except Ap2Error as exc:
        st.rest_error = exc


def row_05_hop(st: _State) -> Deny | None:
    """Row 5: the closing hop (`typ`, signature, `sd_hash`, `cnf`, `aud`, `nonce`), and
    the chain ends in a closed mandate."""
    _run_rest(st)
    error = st.rest_error
    if error is not None and error.code == codes.MANDATE_INVALID_SIGNATURE:
        return st.deny_from("5", error)
    return None


def row_06_times(st: _State) -> Deny | None:
    """Row 6: `exp` and `iat` of both tokens, 5 minutes skew."""
    _run_rest(st)
    error = st.rest_error
    if error is not None and error.code == codes.MANDATE_EXPIRED:
        return st.deny_from("6", error)
    return None


def row_07_claims(st: _State) -> Deny | None:
    """Row 7: `vct` values, contents parse, open claims unchanged in the closed content."""
    _run_rest(st)
    error = st.rest_error
    if error is not None and error.code == codes.MANDATE_SCOPE_MISMATCH:
        return st.deny_from("7", error)
    if error is not None:
        raise RuntimeError("check order broken: a verify_rest refusal no row owns")
    return None


def _chain(st: _State) -> PaymentChain:
    if st.chain is None:
        raise RuntimeError("check order broken: no verified chain after rows 5 to 7")
    return st.chain


def _open_payment(st: _State) -> Any:
    content = _chain(st).open_content
    if content is None:
        raise RuntimeError("check order broken: a one-token chain passed row 1")
    return content


# Rows 8 to 11: shop, checkout, transaction, amount.


def row_08_payee(st: _State) -> Deny | None:
    """Row 8: `payee.id` is a registered shop."""
    shop = st.inp.registry.by_id(_chain(st).closed_content.payee.id)
    if shop is None:
        return st.deny(
            "8",
            codes.MANDATE_SCOPE_MISMATCH,
            RULE_PAYEE_UNREGISTERED,
            "the payee is not a shop registered with this layer",
        )
    st.shop = shop
    return None


def row_09_merchant_authorization(st: _State) -> Deny | None:
    """Row 9: the checkout JWT verified under the shop's gateway keys (the caller's
    awaited verdict)."""
    shop = st.shop
    verdict = st.inp.gateway
    if shop is None:
        raise RuntimeError("check order broken: no shop after row 8")
    if verdict is None or verdict.shop_id != shop.id:
        raise ValueError("row 9 needs the gateway verdict for the shop shop_for_gateway gave")
    if verdict.error is not None:
        if verdict.error.code != codes.MERCHANT_AUTHORIZATION_INVALID:
            raise ValueError("a gateway verdict error must be merchant_authorization_invalid")
        return st.deny_from("9", verdict.error)
    if verdict.checkout is None:
        raise ValueError("a gateway verdict needs a checkout or an error")
    st.checkout = verdict.checkout
    return None


def row_10_transaction_id(st: _State) -> Deny | None:
    """Row 10: the closed mandate's `transaction_id` is the hash of the checkout JWT."""
    received = _chain(st).closed_content.transaction_id
    if st.transaction_id is None or received != st.transaction_id:
        return st.deny(
            "10",
            codes.MANDATE_SCOPE_MISMATCH,
            RULE_TRANSACTION_ID,
            "transaction_id is not the hash of the checkout JWT sent with the request",
        )
    return None


def _checkout_total(checkout: Mapping[str, Any]) -> int | None:
    """The amount of the one `totals` entry of type `total`; None when there is none,
    more than one, or its amount is not an integer."""
    totals = checkout.get("totals")
    if not isinstance(totals, list):
        return None
    found = [t for t in totals if isinstance(t, Mapping) and t.get("type") == "total"]
    if len(found) != 1:
        return None
    amount = found[0].get("amount")
    if not isinstance(amount, int) or isinstance(amount, bool):
        return None
    return amount


def row_11_amount(st: _State) -> Deny | None:
    """Row 11: the amount is 1 to 10^12; the currency is `GEL`, the set's and every limit's;
    the checkout `currency` and its one `total` entry equal `payment_amount`."""
    payment = _chain(st).closed_content.payment_amount
    checkout = st.checkout
    if checkout is None:
        raise RuntimeError("check order broken: no checkout after row 9")

    def fail(message: str, expected: str, received: str) -> Deny:
        return st.deny(
            "11",
            codes.MANDATE_SCOPE_MISMATCH,
            RULE_PAYMENT_AMOUNT,
            message,
            expected=expected,
            received=received,
        )

    if not AMOUNT_MIN <= payment.amount <= AMOUNT_MAX:
        return fail(
            "the payment amount is outside 1 to 10^12 minor units",
            f"{AMOUNT_MIN}..{AMOUNT_MAX}",
            str(payment.amount),
        )
    limit_currencies = {
        c.currency for c in _open_payment(st).constraints if isinstance(c, AmountRange | Budget)
    }
    for expected in (CURRENCY, _set(st).currency, *sorted(limit_currencies)):
        if payment.currency != expected:
            return fail(
                "the payment currency is not the currency of the limits", expected, payment.currency
            )
    checkout_currency = checkout.get("currency")
    if checkout_currency != payment.currency:
        return fail(
            "the checkout currency differs from the payment currency",
            payment.currency,
            str(checkout_currency) if isinstance(checkout_currency, str) else "none",
        )
    total = _checkout_total(checkout)
    if total is None or total <= 0:
        return fail("the checkout has no single non-zero total entry", str(payment.amount), "none")
    if total != payment.amount:
        return fail(
            "the checkout total differs from the payment amount", str(payment.amount), str(total)
        )
    return None


# Rows 12 to 16: the open mandates' deny constraints, and the card.


def _stored_open_checkout(st: _State) -> OpenCheckoutContent:
    if st.open_checkout is None:
        try:
            content = sdjwt.parse(_set(st).open_checkout).content()
            st.open_checkout = OpenCheckoutContent.model_validate(content)
        except (Ap2Error, ValidationError, ValueError) as exc:
            raise ValueError("the stored open checkout mandate does not parse") from exc
    return st.open_checkout


def _checkout_lines(checkout: Mapping[str, Any]) -> list[CheckoutLine] | None:
    """The verified checkout's `line_items` as the evaluator reads them: one line per
    entry, `id` = the entry's `item.id`, `quantity` = its `quantity` (as the gateway's
    `MandateConstraints.Items` reads them). An absent `line_items` is no line. None when
    the list or a line is malformed (no string `item.id`, a quantity that is not an
    integer); the quantity range is the evaluator's."""
    found = checkout.get("line_items", [])
    if not isinstance(found, list):
        return None
    lines: list[CheckoutLine] = []
    for line in found:
        if not isinstance(line, Mapping):
            return None
        item = line.get("item")
        quantity = line.get("quantity")
        if not isinstance(item, Mapping) or not isinstance(item.get("id"), str):
            return None
        if not isinstance(quantity, int) or isinstance(quantity, bool):
            return None
        title = item.get("title")
        lines.append(
            CheckoutLine(
                id=item["id"],
                title=title if isinstance(title, str) else None,
                quantity=quantity,
            )
        )
    return lines


def row_12_checkout_scope(st: _State) -> Deny | None:
    """Row 12: the checkout fits the set's open checkout mandate, every constraint in
    mandate order. `allowed_merchants` is checked against the registry entry found through
    `payee.id` [N15g]; `line_items` against the lines of the verified checkout, by
    `check_line_items` (exactly the units the requirements ask for, each unit an
    acceptable item). An `allowed[]` or `acceptable_items[]` entry left undisclosed is
    absent [R8j]."""
    shop = st.shop
    checkout = st.checkout
    if shop is None or checkout is None:
        raise RuntimeError("check order broken: no shop or checkout after rows 8 and 9")
    merchant = Merchant(id=shop.id, name=shop.name, website=shop.website)
    for constraint in _stored_open_checkout(st).constraints:
        try:
            if isinstance(constraint, AllowedMerchants):
                check_allowed_merchants(constraint, merchant)
            elif isinstance(constraint, LineItems):
                lines = _checkout_lines(checkout)
                if lines is None:
                    return st.deny(
                        "12",
                        codes.MANDATE_SCOPE_MISMATCH,
                        constraint.type,
                        "the checkout has a line without an item id or an integer quantity",
                    )
                check_line_items(constraint, lines)
        except Ap2Error as exc:
            return st.deny_from("12", exc)
    return None


def row_13_allowed_payees(st: _State) -> Deny | None:
    """Row 13: `payment.allowed_payees`."""
    payee = _chain(st).closed_content.payee
    try:
        for constraint in constraints_of(_open_payment(st).constraints, AllowedPayees):
            check_allowed_payees(constraint, payee)
    except Ap2Error as exc:
        return st.deny_from("13", exc)
    return None


def row_14_reference(st: _State) -> Deny | None:
    """Row 14: `payment.reference` equals the set's `open_checkout_digest`."""
    digest = _set(st).open_checkout_digest
    try:
        for constraint in constraints_of(_open_payment(st).constraints, Reference):
            check_reference(constraint, digest)
    except Ap2Error as exc:
        return st.deny_from("14", exc)
    return None


def row_17_card_saved(st: _State) -> Deny | None:
    """Row 17 (run before row 15 [D2 row 36]): a saved card exists. 409, no row, no
    receipt [Q5]."""
    card = st.inp.card
    if card is None or card.state != "saved":
        return st.deny("17", codes.CARD_NOT_SAVED, None, "no card is saved")
    st.card = card
    return None


def row_15_instrument(st: _State) -> Deny | None:
    """Row 15: `payment_instrument.id` is the saved card [N11e]. The stage-3 types of this
    row (`allowed_payment_instruments`, `allowed_pisps`, `execution_date`) are refused by
    row 16 until T20 builds them."""
    card = st.card
    if card is None:
        raise RuntimeError("check order broken: no card after row 17")
    received = _chain(st).closed_content.payment_instrument.id
    if received != card.id:
        return st.deny(
            "15",
            codes.MANDATE_SCOPE_MISMATCH,
            RULE_PAYMENT_INSTRUMENT,
            "the payment instrument is not the saved card",
        )
    return None


def row_16_known_types(st: _State) -> Deny | None:
    """Row 16: a constraint type the layer does not evaluate (unknown, or stage 3)."""
    try:
        check_known_types(_stored_open_checkout(st), _open_payment(st))
    except Ap2Error as exc:
        return st.deny_from("16", exc)
    return None


# Row 18: replay.


def row_18_replay(st: _State) -> Deny | None:
    """Row 18: a live request already holds this `transaction_id` [R4]."""
    live = st.inp.live_request
    if live is None:
        return None
    same_agent = live.agent_kid == st.inp.keyid
    return st.deny(
        "18",
        codes.TRANSACTION_REPLAYED,
        None,
        "this checkout already has a live payment request",
        live_payment_request_id=live.id if same_agent else None,
    )


# Rows 19 to 21: limits, read-only; every broken one is listed.


def row_19_amount_range(st: _State) -> list[BrokenLimit]:
    """Row 19: every broken `payment.amount_range`."""
    amount = _chain(st).closed_content.payment_amount
    found = (
        amount_range_broken(c, amount)
        for c in _open_payment(st).constraints
        if isinstance(c, AmountRange)
    )
    return [entry for entry in found if entry is not None]


def row_20_budget(st: _State) -> list[BrokenLimit]:
    """Row 20: every broken `payment.budget`, with `spent` and `remaining` [P6]. The
    column `budget_max` is checked too, so a set whose column is tighter than its signed
    limit still pauses."""
    ledger = st.inp.ledger
    amount = _chain(st).closed_content.payment_amount
    found = [
        budget_broken(c, amount, spent=ledger.spent, reserved=ledger.reserved)
        for c in _open_payment(st).constraints
        if isinstance(c, Budget)
    ]
    broken = [entry for entry in found if entry is not None]
    over_column = ledger.budget_max is not None and (
        ledger.spent + ledger.reserved + amount.amount > ledger.budget_max
    )
    if over_column and not broken and ledger.budget_max is not None:
        remaining = max(0, ledger.budget_max - ledger.spent - ledger.reserved)
        broken.append(
            BrokenLimit(
                PAYMENT_BUDGET,
                ledger.budget_max,
                amount.amount,
                spent=ledger.spent,
                remaining=remaining,
            )
        )
    return broken


def row_21_recurrence(st: _State) -> list[BrokenLimit]:
    """Row 21: `payment.agent_recurrence` is stage 3 (T20 / D1 row 15). Row 16 already
    refuses a set that carries one, so nothing reaches here to evaluate."""
    return []


# The order.


def _deny_rows() -> tuple[tuple[str, _Row], ...]:
    """Rows in order, looked up by name at call time (so a test can replace one)."""
    module = globals()
    names = (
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
        "row_17_card_saved",
        "row_15_instrument",
        "row_16_known_types",
    )
    return tuple((name, module[name]) for name in names)


_GATEWAY_ROW: Final = "row_09_merchant_authorization"


def _run_until(st: _State, stop: str | None) -> Deny | None:
    for name, row in _deny_rows():
        if name == stop:
            return None
        denied = row(st)
        if denied is not None:
            return denied
    return None


def shop_for_gateway(inp: CheckInput) -> Shop | None:
    """Run rows 1 to 8 and return the shop whose gateway must judge the checkout JWT
    (row 9), or None when an earlier row denies (then `evaluate` denies before row 9 and
    `gateway` may stay None). `inp.gateway` is not read."""
    st = _State(inp)
    if _run_until(st, _GATEWAY_ROW) is not None:
        return None
    return st.shop


def evaluate(inp: CheckInput) -> Outcome:
    """Run the check order and return the one outcome."""
    st = _State(inp)
    denied = _run_until(st, None)
    if denied is not None:
        return denied
    denied = row_18_replay(st)
    if denied is not None:
        return denied
    broken = (*row_19_amount_range(st), *row_20_budget(st), *row_21_recurrence(st))
    chain, shop, checkout, card = _chain(st), st.shop, st.checkout, st.card
    if shop is None or checkout is None or card is None or st.transaction_id is None:
        raise RuntimeError("check order broken: a passed request lacks shop, checkout or card")
    amount = chain.closed_content.payment_amount
    common: dict[str, Any] = {
        "chain": chain,
        "shop": shop,
        "checkout": checkout,
        "card_id": card.id,
        "facts": st.facts(),
        "mandate_set_id": _set(st).id,
        "transaction_id": st.transaction_id,
        "amount": amount.amount,
        "currency": amount.currency,
    }
    if broken:
        return Pause(**common, broken_limits=tuple(broken))
    return Allow(**common)


__all__ = [
    "AMOUNT_MAX",
    "AMOUNT_MIN",
    "CURRENCY",
    "Allow",
    "CardRow",
    "CheckInput",
    "Deny",
    "GatewayVerdict",
    "Ledger",
    "LiveRequest",
    "MandateSetRow",
    "Outcome",
    "Pause",
    "RequestFacts",
    "evaluate",
    "open_payment_jwt_digest_of",
    "shop_for_gateway",
    "transaction_id_of",
]
