"""Builders for payment-request tests: keys, shops, a mandate set, a signed checkout, a
closed payment chain, and `Purchase`, which turns one set of knobs into a `CheckInput`.

Pure helpers, no pytest. Tests import this file after putting its folder on `sys.path`
(pytest runs with `--import-mode=importlib`, so test folders are not importable):

    sys.path.insert(0, str(Path(__file__).parent))
    import checks_support as cs  # noqa: E402

`Purchase()` is a fully valid request that `checks.evaluate` allows. Change one field
(`dataclasses.replace` or keyword arguments) to break exactly one thing.
"""

import dataclasses
from collections.abc import Callable, Mapping, Sequence
from dataclasses import dataclass, field
from typing import Any

from ap2_mandates import errors, hashing, sdjwt
from ap2_mandates.checkout_jwt import (
    attach,
    checkout_hash,
    sign_merchant_authorization,
    verify_checkout_jwt,
)
from ap2_mandates.constraints import (
    AcceptableItem,
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    Budget,
    CheckoutConstraint,
    LineItemRequirement,
    LineItems,
    Merchant,
    Payee,
    PaymentAmount,
    PaymentConstraint,
    PaymentInstrument,
)
from ap2_mandates.errors import Ap2Error
from ap2_mandates.keys import Jwk, generate_es256, kid_of, public_jwk
from ap2_mandates.mandates import (
    CLOSED_TTL_SECONDS,
    VCT_PAYMENT,
    IssuedOpenPair,
    close_payment,
    issue_open_pair,
)
from flitt_ap2_layer.registry import Registry, Shop
from flitt_ap2_layer.services.checks import (
    CardRow,
    CheckInput,
    GatewayVerdict,
    Ledger,
    LiveRequest,
    MandateSetRow,
    shop_for_gateway,
    transaction_id_of,
)

ISSUER = "http://localhost:8090"
NOW = 1_796_552_100  # 2026-12-06T10:15:00Z, as tests/conftest.py START
CARD_ID = "card_test0001"
SET_ID = "ms_test0001"
AMOUNT = 2500
AMOUNT_MAX = 10_000
BUDGET_MAX = 20_000


def _shop(letter: str, key_hash: str) -> Shop:
    host = f"mock-gateway-{letter}.localhost"
    base = f"http://{host}:8091"
    return Shop(
        id=host,
        name=f"Shop {letter.upper()}",
        website=base,
        gateway_url=base,
        gateway_profile_url=f"{base}/.well-known/ucp",
        shop_key_sha256=key_hash,
    )


SHOP_A = _shop("a", "c4def98bbf291102c40130938a9bc5a9a94515502f8e3efa2fa7270a6c532093")
SHOP_B = _shop("b", "6392095cead4f454457241de94b83ecceaefd036f10e56f6d1084bce4cc1bec3")
REGISTRY = Registry(shops=(SHOP_A, SHOP_B))


@dataclass(frozen=True, slots=True)
class TestKeys:
    """Private test keys: the layer's consent key, a second consent key nobody trusts, the
    agent's key, another agent's key, and one gateway key per shop."""

    consent: Jwk
    other_consent: Jwk
    agent: Jwk
    other_agent: Jwk
    gateways: Mapping[str, Jwk]

    @classmethod
    def generate(cls) -> "TestKeys":
        return cls(
            consent=generate_es256(),
            other_consent=generate_es256(),
            agent=generate_es256(),
            other_agent=generate_es256(),
            gateways={SHOP_A.id: generate_es256(), SHOP_B.id: generate_es256()},
        )

    @property
    def consent_keys(self) -> dict[str, Jwk]:
        """The layer's root keys: public consent JWK by `kid`."""
        return {kid_of(self.consent): public_jwk(self.consent)}

    def profile_keys(self, shop_id: str) -> list[Jwk]:
        """A gateway profile's `keys[]` (public, with `kid`)."""
        return [public_jwk(self.gateways[shop_id], with_kid=True)]


KEYS = TestKeys.generate()


def merchant_of(shop: Shop) -> Merchant:
    return Merchant(id=shop.id, name=shop.name, website=shop.website)


def payee_of(shop: Shop) -> Payee:
    return Payee(id=shop.id, name=shop.name, website=shop.website)


def checkout_constraints(*shops: Shop) -> list[CheckoutConstraint]:
    """`checkout.allowed_merchants` for the shops (default: shop A)."""
    return [AllowedMerchants(allowed=[merchant_of(s) for s in shops or (SHOP_A,)])]


def payment_constraints(
    *shops: Shop, amount_max: int = AMOUNT_MAX, budget_max: int | None = BUDGET_MAX
) -> list[PaymentConstraint]:
    """`allowed_payees` (default: shop A), `amount_range` and `budget`, all in GEL. The
    `payment.reference` is appended by `issue_open_pair`."""
    found: list[PaymentConstraint] = [
        AllowedPayees(allowed=[payee_of(s) for s in shops or (SHOP_A,)]),
        AmountRange(currency="GEL", max=amount_max),
    ]
    if budget_max is not None:
        found.append(Budget(max=budget_max, currency="GEL"))
    return found


@dataclass(frozen=True, slots=True)
class IssuedSet:
    """An issued open pair and the `mandate_sets` row the layer would store for it."""

    pair: IssuedOpenPair
    row: MandateSetRow
    budget_max: int | None


def issue_set(
    *,
    checkout: Sequence[CheckoutConstraint] | None = None,
    payment: Sequence[PaymentConstraint] | None = None,
    agent: Jwk | None = None,
    consent: Jwk | None = None,
    now: int = NOW,
    set_id: str = SET_ID,
    state: str = "active",
    currency: str = "GEL",
    budget_max: int | None = BUDGET_MAX,
) -> IssuedSet:
    """Sign an open pair with the consent key (default `KEYS.consent`) for the agent key
    (default `KEYS.agent`), valid 7 days from `now`."""
    agent_key = agent or KEYS.agent
    pair = issue_open_pair(
        checkout_constraints=list(checkout if checkout is not None else checkout_constraints()),
        payment_constraints=list(
            payment if payment is not None else payment_constraints(budget_max=budget_max)
        ),
        agent_jwk=public_jwk(agent_key),
        consent_key=consent or KEYS.consent,
        now=now,
        valid_days=7,
    )
    row = MandateSetRow(
        id=set_id,
        state=state,
        agent_kid=kid_of(agent_key),
        open_checkout=pair.open_checkout,
        open_checkout_digest=pair.open_checkout_digest,
        open_payment_jwt_digest=pair.open_payment_jwt_digest,
        currency=currency,
    )
    return IssuedSet(pair=pair, row=row, budget_max=budget_max)


DEFAULT_SET = issue_set()


def make_checkout(
    *,
    amount: int = AMOUNT,
    currency: str = "GEL",
    checkout_id: str = "chk_test0001",
    totals: list[dict[str, Any]] | None = None,
) -> dict[str, Any]:
    """A UCP-shaped checkout with one line and `totals` (subtotal and total = `amount`)."""
    return {
        "id": checkout_id,
        "status": "ready_for_complete",
        "currency": currency,
        "line_items": [
            {"id": "li_1", "quantity": 1, "item": {"id": "tea-01", "title": "Tea", "price": amount}}
        ],
        "totals": totals
        if totals is not None
        else [{"type": "subtotal", "amount": amount}, {"type": "total", "amount": amount}],
    }


def sign_checkout(checkout: Mapping[str, Any], gateway_key: Jwk) -> str:
    """The attached checkout JWT, as the gateway serves it."""
    return attach(checkout, sign_merchant_authorization(checkout, gateway_key))


def close_raw(
    open_payment: str, content: Mapping[str, Any], *, agent_key: Jwk, nonce: str, aud: str, now: int
) -> str:
    """Close an open payment with a hand-made closed content (to reach rows 7 and 10,
    which `close_payment` never breaks)."""
    hop = sdjwt.build_hop(
        dict(content),
        [],
        key=agent_key,
        open_presentation=open_payment,
        iat=now,
        aud=aud,
        nonce=nonce,
    )
    return sdjwt.join_chain(open_payment, hop)


def closed_content(
    *,
    transaction_id: str,
    payee: Payee,
    amount: int,
    currency: str,
    card_id: str,
    now: int,
    vct: str = VCT_PAYMENT,
) -> dict[str, Any]:
    return {
        "vct": vct,
        "transaction_id": transaction_id,
        "payee": payee.model_dump(exclude_none=True),
        "payment_amount": {"amount": amount, "currency": currency},
        "payment_instrument": {"id": card_id, "type": "card"},
        "iat": now,
        "exp": now + CLOSED_TTL_SECONDS,
    }


def gateway_verdict(shop: Shop, checkout_jwt: str, keys: Sequence[Jwk]) -> GatewayVerdict:
    """What `registry.verify_checkout` gives the caller, without the network."""
    try:
        return GatewayVerdict(shop_id=shop.id, checkout=verify_checkout_jwt(checkout_jwt, keys))
    except Ap2Error as exc:
        return GatewayVerdict(shop_id=shop.id, error=exc)


@dataclass(frozen=True)
class Purchase:
    """One payment request. Defaults: agent A buys 25.00 GEL at shop A with the saved card,
    inside every limit. `build()` gives the `CheckInput`; the gateway verdict is made the
    way T15b makes it (shop from `shop_for_gateway`, then verify under that shop's keys).

    Knobs that break exactly one row: see `tests/test_checks_table.py`.
    """

    issued: IssuedSet = DEFAULT_SET
    shop: Shop = SHOP_A
    payee: Payee | None = None  # default: payee_of(shop)
    amount: int = AMOUNT
    currency: str = "GEL"
    card_id: str = CARD_ID
    checkout: Mapping[str, Any] | None = None  # default: make_checkout(amount, currency)
    gateway_key: Jwk | None = None  # signs the checkout; default: the shop's own key
    closing_key: Jwk | None = None  # signs the hop; default KEYS.agent
    closing_checkout_jwt: str | None = None  # the checkout the chain is closed for
    aud: str = ISSUER
    closed_at: int = NOW
    raw_content: Mapping[str, Any] | None = None  # replaces the closed content
    payment_mandate: str | None = None  # replaces the whole chain
    keyid: str | None = None  # default: kid of KEYS.agent
    mandate_set: MandateSetRow | None = field(default=None)
    no_mandate_set: bool = False
    card: CardRow | None = CardRow(id=CARD_ID, state="saved")
    ledger: Ledger | None = None  # default: 0 spent, 0 reserved, issued.budget_max
    live_request: LiveRequest | None = None
    consent_keys: Mapping[str, Mapping[str, object]] | None = None
    now: int = NOW

    def replace(self, **changes: Any) -> "Purchase":
        return dataclasses.replace(self, **changes)

    def checkout_payload(self) -> Mapping[str, Any]:
        if self.checkout is not None:
            return self.checkout
        return make_checkout(amount=self.amount, currency=self.currency)

    def checkout_jwt(self) -> str:
        key = self.gateway_key or KEYS.gateways[self.shop.id]
        return sign_checkout(self.checkout_payload(), key)

    def chain(self, checkout_jwt: str) -> str:
        if self.payment_mandate is not None:
            return self.payment_mandate
        closing_jwt = self.closing_checkout_jwt or checkout_jwt
        agent_key = self.closing_key or KEYS.agent
        open_payment = self.issued.pair.open_payment
        if self.raw_content is not None:
            return close_raw(
                open_payment,
                self.raw_content,
                agent_key=agent_key,
                nonce=checkout_hash(closing_jwt),
                aud=self.aud,
                now=self.closed_at,
            )
        return close_payment(
            open_payment,
            agent_key=agent_key,
            transaction_id=checkout_hash(closing_jwt),
            payee=self.payee or payee_of(self.shop),
            payment_amount=PaymentAmount(amount=self.amount, currency=self.currency),
            payment_instrument=PaymentInstrument(id=self.card_id, type="card"),
            aud=self.aud,
            now=self.closed_at,
        )

    def build(self) -> CheckInput:
        checkout_jwt = self.checkout_jwt()
        mandate_set = None if self.no_mandate_set else (self.mandate_set or self.issued.row)
        inp = CheckInput(
            keyid=self.keyid or kid_of(KEYS.agent),
            payment_mandate=self.chain(checkout_jwt),
            checkout_jwt=checkout_jwt,
            mandate_set=mandate_set,
            card=self.card,
            registry=REGISTRY,
            gateway=None,
            ledger=self.ledger or Ledger(spent=0, reserved=0, budget_max=self.issued.budget_max),
            live_request=self.live_request,
            issuer=ISSUER,
            consent_keys=self.consent_keys or KEYS.consent_keys,
            now=self.now,
        )
        shop = shop_for_gateway(inp)
        if shop is None:
            return inp
        verdict = gateway_verdict(shop, checkout_jwt, KEYS.profile_keys(shop.id))
        return dataclasses.replace(inp, gateway=verdict)


def drop_disclosures(presentation: str) -> str:
    """The presentation with only its first disclosure (the content) kept: every
    `allowed[]` entry becomes undisclosed."""
    parts = presentation.split("~")
    return "~".join([parts[0], parts[1], ""])


def other_signature(chain: str, donor: str) -> str:
    """`chain` whose root JWT carries the signature of `donor`'s root JWT (same key, other
    payload): the root `kid` is known, the signature fails."""
    head, payload, _ = sdjwt.issuer_jwt(chain).split(".")
    donor_sig = sdjwt.issuer_jwt(donor).split(".")[2]
    return f"{head}.{payload}.{donor_sig}" + chain[len(sdjwt.issuer_jwt(chain)) :]


def buy_checkout(
    lines: Sequence[tuple[str, int]], *, amount: int = AMOUNT, checkout_id: str = "chk_buy0001"
) -> dict[str, Any]:
    """`make_checkout` whose `line_items` are the given (`item.id`, `quantity`) pairs, one
    line each (UCP shape: `{"id", "quantity", "item": {"id", "title", "price"}}`); the
    totals stay `amount`."""
    checkout = make_checkout(amount=amount, checkout_id=checkout_id)
    checkout["line_items"] = [
        {"id": f"li_{n}", "quantity": quantity, "item": {"id": item, "title": item, "price": 1}}
        for n, (item, quantity) in enumerate(lines, start=1)
    ]
    return checkout


def line_items(*requirements: tuple[int, Sequence[str]]) -> LineItems:
    """`checkout.line_items` with one requirement per (`quantity`, acceptable item ids);
    requirement ids `r1`, `r2`, ... and each item's title equal to its id."""
    return LineItems(
        items=[
            LineItemRequirement(
                id=f"r{n}",
                quantity=quantity,
                acceptable_items=[AcceptableItem(id=item, title=item) for item in items],
            )
            for n, (quantity, items) in enumerate(requirements, start=1)
        ]
    )


def buy_order_set(*requirements: tuple[int, Sequence[str]]) -> IssuedSet:
    """A set issued from a buy-order proposal: shop A's `allowed_merchants` plus
    `line_items(*requirements)`, the default payment limits."""
    return issue_set(checkout=[*checkout_constraints(), line_items(*requirements)])


def drop_disclosures_where(presentation: str, undisclose: Callable[[Any], bool]) -> str:
    """The presentation without the disclosures whose value `undisclose` accepts (an
    `acceptable_items[]` or `allowed[]` entry the holder chose not to show). The issuer
    JWT is untouched, so its signature still verifies."""
    jwt, *rest = presentation.split("~")
    kept = [text for text in rest if text and not undisclose(sdjwt.parse_disclosure(text).value)]
    return sdjwt.presentation(jwt, kept)


def with_undisclosed(issued: IssuedSet, undisclose: Callable[[Any], bool]) -> IssuedSet:
    """`issued` whose stored open checkout lacks the disclosures `undisclose` accepts; the
    stored digests stay those of the token as issued."""
    open_checkout = drop_disclosures_where(issued.pair.open_checkout, undisclose)
    return dataclasses.replace(
        issued, row=dataclasses.replace(issued.row, open_checkout=open_checkout)
    )


def retyped_root(chain: str, typ: str, key: Jwk) -> str:
    """`chain` whose root JWT is signed again by `key` with header `typ` (same payload):
    the root `kid` is known and the signature verifies, the `typ` is wrong."""
    root = sdjwt.issuer_jwt(chain)
    header = sdjwt.parse_jws(root).header | {"typ": typ}
    payload = sdjwt.parse_jws(root).payload
    return sdjwt.sign_jws(header, payload, key) + chain[len(root) :]


def with_extra_disclosure(chain: str) -> str:
    """`chain` with one disclosure the root token does not reference (row 1,
    `token.disclosures`)."""
    root = sdjwt.issuer_jwt(chain)
    extra = sdjwt.element_disclosure("not referenced").text
    return f"{root}~{extra}" + chain[len(root) :]


__all__ = [
    "AMOUNT",
    "buy_checkout",
    "buy_order_set",
    "drop_disclosures_where",
    "line_items",
    "retyped_root",
    "with_extra_disclosure",
    "with_undisclosed",
    "CARD_ID",
    "DEFAULT_SET",
    "ISSUER",
    "KEYS",
    "NOW",
    "REGISTRY",
    "SHOP_A",
    "SHOP_B",
    "IssuedSet",
    "Purchase",
    "TestKeys",
    "checkout_constraints",
    "close_raw",
    "closed_content",
    "drop_disclosures",
    "errors",
    "gateway_verdict",
    "hashing",
    "issue_set",
    "make_checkout",
    "other_signature",
    "payment_constraints",
    "sign_checkout",
    "transaction_id_of",
]
