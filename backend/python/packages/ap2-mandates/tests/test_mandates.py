"""Issuing and closing mandates: the layouts of part 04, sections 2.3 to 2.8."""

import json
from typing import Any

import pytest

from ap2_mandates import b64, hashing, keys, mandates, sdjwt
from ap2_mandates.constraints import (
    AcceptableItem,
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    Budget,
    LineItemRequirement,
    LineItems,
    Merchant,
    Payee,
    PaymentAmount,
    PaymentInstrument,
    Pisp,
    Reference,
    UnknownConstraint,
)
from ap2_mandates.keys import Jwk

NOW = 1_800_000_000
AUD = "https://gateway-a.test"
CHECKOUT_JWT = "eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18xIn0.c2ln"

CONSENT: Jwk = keys.generate_es256()
AGENT: Jwk = keys.generate_es256()
AGENT_PUBLIC = keys.public_jwk(AGENT)

PAYEE = Payee(id="shop-a", name="Shop A", website="https://shop-a.test")
AMOUNT = PaymentAmount(amount=4500, currency="GEL")
INSTRUMENT = PaymentInstrument(id="card-1", type="card")
MERCHANTS = AllowedMerchants(
    allowed=[Merchant(id="shop-a", name="Shop A"), Merchant(id="shop-b", website="https://b.test")]
)
LINE_ITEMS = LineItems(
    items=[
        LineItemRequirement(
            id="req-1",
            quantity=2,
            acceptable_items=[
                AcceptableItem(id="sku-1", title="Bread"),
                AcceptableItem(id="sku-2", title="Rye bread"),
            ],
        )
    ]
)


def decode(part: str) -> Any:
    return json.loads(b64.decode(part))


def layout(presentation: str) -> tuple[dict[str, Any], dict[str, Any], list[Any]]:
    """Header, payload and decoded disclosures of one presentation."""
    jwt, *disclosures, last = presentation.split("~")
    assert last == ""
    header, payload, _ = jwt.split(".")
    return decode(header), decode(payload), [decode(d) for d in disclosures]


def open_checkout(**options: Any) -> str:
    return mandates.issue_open_checkout(
        options.pop("constraints", [MERCHANTS, LINE_ITEMS]),
        agent_jwk=options.pop("agent_jwk", AGENT_PUBLIC),
        consent_key=options.pop("consent_key", CONSENT),
        iat=options.pop("iat", NOW),
        exp=options.pop("exp", NOW + 3600),
    )


# Open mandates.


def test_open_checkout_layout() -> None:
    presentation = open_checkout()
    header, payload, disclosures = layout(presentation)
    assert header == {"alg": "ES256", "typ": "dc+sd-jwt", "kid": keys.kid_of(CONSENT)}
    assert set(payload) == {"delegate_payload", "_sd_alg"}
    assert payload["_sd_alg"] == "sha-256"
    texts = presentation.split("~")[1:-1]
    assert payload["delegate_payload"] == [{"...": hashing.sd_hash(texts[0])}]
    _, content = disclosures[0]
    assert set(content) == {"vct", "constraints", "cnf", "iat", "exp"}
    assert content["vct"] == "mandate.checkout.open.1"
    assert (content["iat"], content["exp"]) == (NOW, NOW + 3600)
    assert content["cnf"] == {"jwk": AGENT_PUBLIC}
    merchants, items = content["constraints"]
    # One array-element disclosure per allowed[] and acceptable_items[] entry, in order.
    assert merchants["type"] == "checkout.allowed_merchants"
    assert merchants["allowed"] == [{"...": hashing.sd_hash(t)} for t in texts[1:3]]
    acceptable = items["items"][0]["acceptable_items"]
    assert acceptable == [{"...": hashing.sd_hash(t)} for t in texts[3:5]]
    assert [d[1] for d in disclosures[1:]] == [
        {"id": "shop-a", "name": "Shop A"},
        {"id": "shop-b", "website": "https://b.test"},
        {"id": "sku-1", "title": "Bread"},
        {"id": "sku-2", "title": "Rye bread"},
    ]
    assert all(len(d) == 2 for d in disclosures)
    assert sdjwt.signature_valid(presentation.split("~")[0], keys.public_jwk(CONSENT))


def test_open_checkout_resolves_back_to_the_constraints() -> None:
    content = sdjwt.parse(open_checkout()).content()
    parsed = mandates.OpenCheckoutContent.model_validate(content)
    assert parsed.constraints == [MERCHANTS, LINE_ITEMS]


def test_open_payment_conceals_allowed_payees_only() -> None:
    constraints = [
        AmountRange(currency="GEL", max=10_000, min=100),
        Budget(max=50_000, currency="GEL"),
        AllowedPayees(allowed=[PAYEE, Payee(id="shop-b", name="Shop B")]),
    ]
    presentation = mandates.issue_open_payment(
        constraints, agent_jwk=AGENT_PUBLIC, consent_key=CONSENT, iat=NOW, exp=NOW + 60
    )
    _, _, disclosures = layout(presentation)
    content = disclosures[0][1]
    assert content["vct"] == "mandate.payment.open.1"
    assert content["constraints"][0] == {
        "type": "payment.amount_range",
        "currency": "GEL",
        "max": 10_000,
        "min": 100,
    }
    assert content["constraints"][1] == {"type": "payment.budget", "max": 50_000, "currency": "GEL"}
    assert all("..." in entry for entry in content["constraints"][2]["allowed"])
    assert len(disclosures) == 3
    parsed = mandates.OpenPaymentContent.model_validate(sdjwt.parse(presentation).content())
    assert parsed.constraints == constraints


def test_open_mandate_publishes_only_the_public_agent_key() -> None:
    with_extras = AGENT_PUBLIC | {"kid": "agent", "alg": "ES256"}
    _, _, disclosures = layout(open_checkout(agent_jwk=with_extras))
    assert disclosures[0][1]["cnf"] == {"jwk": AGENT_PUBLIC}


@pytest.mark.parametrize(
    "options",
    [
        {"constraints": [UnknownConstraint(type="checkout.other")]},
        {"constraints": [Budget(max=1, currency="GEL")]},
        {"agent_jwk": AGENT},
        {"consent_key": keys.public_jwk(CONSENT)},
        {"exp": NOW},
    ],
    ids=[
        "unknown-type",
        "payment-type",
        "private-agent-jwk",
        "public-consent-key",
        "exp-not-after-iat",
    ],
)
def test_open_checkout_refuses_bad_input(options: dict[str, Any]) -> None:
    with pytest.raises(ValueError):
        open_checkout(**options)


def test_open_payment_refuses_a_checkout_type() -> None:
    with pytest.raises(ValueError):
        mandates.issue_open_payment(
            [MERCHANTS],  # ty: ignore[invalid-argument-type] - the wrong kind on purpose
            agent_jwk=AGENT_PUBLIC,
            consent_key=CONSENT,
            iat=NOW,
            exp=NOW + 60,
        )


# The open pair.


@pytest.mark.parametrize("valid_days", [1, 30])
def test_open_pair_times_and_reference(valid_days: int) -> None:
    pair = mandates.issue_open_pair(
        checkout_constraints=[MERCHANTS],
        payment_constraints=[AmountRange(currency="GEL", max=10_000)],
        agent_jwk=AGENT_PUBLIC,
        consent_key=CONSENT,
        now=NOW,
        valid_days=valid_days,
    )
    assert (pair.iat, pair.exp) == (NOW, NOW + valid_days * mandates.DAY_SECONDS)
    checkout = sdjwt.parse(pair.open_checkout).content()
    payment = sdjwt.parse(pair.open_payment).content()
    assert (
        (checkout["iat"], checkout["exp"])
        == (payment["iat"], payment["exp"])
        == (pair.iat, pair.exp)
    )
    reference = {
        "type": "payment.reference",
        "conditional_transaction_id": hashing.sd_hash(pair.open_checkout),
    }
    assert payment["constraints"][-1] == reference
    assert pair.open_checkout_digest == reference["conditional_transaction_id"]
    assert pair.open_payment_jwt_digest == hashing.sd_hash(pair.open_payment.split("~")[0])


@pytest.mark.parametrize("valid_days", [0, 31])
def test_open_pair_refuses_valid_days_out_of_range(valid_days: int) -> None:
    with pytest.raises(ValueError):
        mandates.issue_open_pair(
            checkout_constraints=[],
            payment_constraints=[],
            agent_jwk=AGENT_PUBLIC,
            consent_key=CONSENT,
            now=NOW,
            valid_days=valid_days,
        )


def test_open_pair_refuses_a_reference_from_the_caller() -> None:
    with pytest.raises(ValueError):
        mandates.issue_open_pair(
            checkout_constraints=[],
            payment_constraints=[Reference(conditional_transaction_id="x")],
            agent_jwk=AGENT_PUBLIC,
            consent_key=CONSENT,
            now=NOW,
            valid_days=7,
        )


# Closing.


def test_close_checkout_layout() -> None:
    opened = open_checkout()
    text = mandates.close_checkout(
        opened, agent_key=AGENT, checkout_jwt=CHECKOUT_JWT, aud=AUD, now=NOW, nonce="n-1"
    )
    assert text.startswith(opened[:-1] + "~~")
    hop = text[len(opened) + 1 :]
    header, payload, disclosures = layout(hop)
    assert header == {"alg": "ES256", "typ": "kb+sd-jwt"}
    assert set(payload) == {"delegate_payload", "_sd_alg", "sd_hash", "iat", "aud", "nonce"}
    assert payload["sd_hash"] == hashing.sd_hash(opened)
    assert (payload["iat"], payload["aud"], payload["nonce"]) == (NOW, AUD, "n-1")
    _, content = disclosures[0]
    texts = hop.split("~")[1:-1]
    assert content == {
        "vct": "mandate.checkout.1",
        "_sd": [hashing.sd_hash(texts[1])],
        "checkout_hash": hashing.sd_hash(CHECKOUT_JWT),
        "iat": NOW,
        "exp": NOW + 600,
    }
    assert disclosures[1][1:] == ["checkout_jwt", CHECKOUT_JWT]
    assert sdjwt.signature_valid(hop.split("~")[0], AGENT_PUBLIC)


def test_close_checkout_default_nonce_is_16_random_bytes() -> None:
    opened = open_checkout()
    nonces = set()
    for _ in range(2):
        text = mandates.close_checkout(
            opened, agent_key=AGENT, checkout_jwt=CHECKOUT_JWT, aud=AUD, now=NOW
        )
        _, payload, _ = layout(text.split("~~")[1])
        assert len(b64.decode(payload["nonce"])) == 16
        nonces.add(payload["nonce"])
    assert len(nonces) == 2


def test_close_refuses_bad_input() -> None:
    opened = open_checkout()
    with pytest.raises(ValueError):
        mandates.close_checkout(
            opened[:-1], agent_key=AGENT, checkout_jwt=CHECKOUT_JWT, aud=AUD, now=NOW
        )
    with pytest.raises(ValueError):
        mandates.close_checkout(
            opened, agent_key=AGENT_PUBLIC, checkout_jwt=CHECKOUT_JWT, aud=AUD, now=NOW
        )
    with pytest.raises(ValueError):
        mandates.close_payment(
            opened,
            agent_key=AGENT_PUBLIC,
            transaction_id="tx",
            payee=PAYEE,
            payment_amount=AMOUNT,
            payment_instrument=INSTRUMENT,
            aud=AUD,
            now=NOW,
        )


def test_close_payment_layout_without_optional_fields() -> None:
    opened = mandates.issue_open_payment(
        [], agent_jwk=AGENT_PUBLIC, consent_key=CONSENT, iat=NOW, exp=NOW + 60
    )
    text = mandates.close_payment(
        opened,
        agent_key=AGENT,
        transaction_id="tx-hash",
        payee=PAYEE,
        payment_amount=AMOUNT,
        payment_instrument=INSTRUMENT,
        aud=AUD,
        now=NOW,
    )
    header, payload, disclosures = layout(text.split("~~")[1])
    assert header["typ"] == "kb+sd-jwt"
    assert (payload["aud"], payload["nonce"]) == (AUD, "tx-hash")
    assert payload["sd_hash"] == hashing.sd_hash(opened)
    assert len(disclosures) == 1
    assert disclosures[0][1] == {
        "vct": "mandate.payment.1",
        "transaction_id": "tx-hash",
        "payee": {"id": "shop-a", "name": "Shop A", "website": "https://shop-a.test"},
        "payment_amount": {"amount": 4500, "currency": "GEL"},
        "payment_instrument": {"id": "card-1", "type": "card"},
        "iat": NOW,
        "exp": NOW + 600,
    }


def test_close_payment_carries_optional_fields() -> None:
    opened = mandates.issue_open_payment(
        [], agent_jwk=AGENT_PUBLIC, consent_key=CONSENT, iat=NOW, exp=NOW + 60
    )
    pisp = Pisp(legal_name="P LLC", brand_name="P", domain_name="p.test")
    text = mandates.close_payment(
        opened,
        agent_key=AGENT,
        transaction_id="tx",
        payee=PAYEE,
        payment_amount=AMOUNT,
        payment_instrument=INSTRUMENT,
        aud=AUD,
        now=NOW,
        execution_date="2027-01-15T00:00:00Z",
        pisp=pisp,
    )
    content = mandates.ClosedPaymentContent.model_validate(
        sdjwt.parse(text.split("~~")[1]).content()
    )
    assert content.execution_date == "2027-01-15T00:00:00Z"
    assert content.pisp == pisp


# Approval.


def test_approval_is_one_root_token() -> None:
    text = mandates.issue_approval(
        consent_key=CONSENT,
        transaction_id="tx",
        payee=PAYEE,
        payment_amount=AMOUNT,
        payment_instrument=INSTRUMENT,
        now=NOW,
    )
    assert "~~" not in text
    header, payload, disclosures = layout(text)
    assert header == {"alg": "ES256", "typ": "dc+sd-jwt", "kid": keys.kid_of(CONSENT)}
    assert set(payload) == {"delegate_payload", "_sd_alg"}
    assert len(disclosures) == 1
    content = mandates.ClosedPaymentContent.model_validate(disclosures[0][1])
    assert (content.iat, content.exp) == (NOW, NOW + mandates.APPROVAL_TTL_SECONDS)
    assert content.transaction_id == "tx"


def test_approval_refuses_a_public_consent_key() -> None:
    with pytest.raises(ValueError):
        mandates.issue_approval(
            consent_key=keys.public_jwk(CONSENT),
            transaction_id="tx",
            payee=PAYEE,
            payment_amount=AMOUNT,
            payment_instrument=INSTRUMENT,
            now=NOW,
        )
