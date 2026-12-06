"""The chain verifier: one test per check V1 to V18 (part 04, section 5.2), each with a
wrong value giving the stated code and rule, plus the R10 cases and the valid chains."""

import json
from collections.abc import Collection, Mapping, Sequence
from typing import Any

import pytest

from ap2_mandates import b64, errors, hashing, keys, mandates, sdjwt, verify
from ap2_mandates.constraints import (
    AllowedMerchants,
    AllowedPayees,
    AmountRange,
    Merchant,
    Payee,
    PaymentAmount,
    PaymentInstrument,
)
from ap2_mandates.errors import Ap2Error
from ap2_mandates.keys import Jwk

NOW = 1_800_000_000
AUD = "https://gateway-a.test"
NONCE = "bm9uY2Utb2YtdGVzdA"
CHECKOUT_JWT = "eyJhbGciOiJFUzI1NiJ9.eyJpZCI6ImNoa18xIn0.c2ln"
INVALID = errors.MANDATE_INVALID_SIGNATURE
SCOPE = errors.MANDATE_SCOPE_MISMATCH
EXPIRED = errors.MANDATE_EXPIRED

CONSENT: Jwk = keys.generate_es256()
AGENT: Jwk = keys.generate_es256()
OTHER: Jwk = keys.generate_es256()
KID = keys.kid_of(CONSENT)
ROOT_KEYS = {KID: keys.public_jwk(CONSENT)}

PAYEE = Payee(id="shop-a", name="Shop A", website="https://shop-a.test")
AMOUNT = PaymentAmount(amount=4500, currency="GEL")
INSTRUMENT = PaymentInstrument(id="card-1", type="card", description="Visa 4242")


# Builders of chains with any value changed.


def open_content(**changes: Any) -> dict[str, Any]:
    content: dict[str, Any] = {
        "vct": mandates.VCT_OPEN_CHECKOUT,
        "constraints": [],
        "cnf": {"jwk": keys.public_jwk(AGENT)},
        "iat": NOW - 60,
        "exp": NOW + 3600,
    }
    return _apply(content, changes)


def closed_content(**changes: Any) -> tuple[dict[str, Any], list[sdjwt.Disclosure]]:
    jwt_disclosure = sdjwt.property_disclosure("checkout_jwt", CHECKOUT_JWT)
    content: dict[str, Any] = {
        "vct": mandates.VCT_CHECKOUT,
        "_sd": [jwt_disclosure.digest],
        "checkout_hash": hashing.sd_hash(CHECKOUT_JWT),
        "iat": NOW - 30,
        "exp": NOW + 570,
    }
    return _apply(content, changes), [jwt_disclosure]


def _apply(content: dict[str, Any], changes: Mapping[str, Any]) -> dict[str, Any]:
    for name, value in changes.items():
        if value is DROP:
            content.pop(name, None)
        else:
            content[name] = value
    return content


DROP = object()


def root(
    content: Mapping[str, Any] | None = None,
    nested: Sequence[sdjwt.Disclosure] = (),
    *,
    key: Jwk = CONSENT,
    header: Mapping[str, Any] | None = None,
) -> str:
    return sdjwt.build_token(
        header={"typ": sdjwt.TYP_ROOT, "kid": KID} if header is None else header,
        content=open_content() if content is None else content,
        nested=list(nested),
        key=key,
    )


def chain(
    open_presentation: str | None = None,
    content: Mapping[str, Any] | None = None,
    nested: Sequence[sdjwt.Disclosure] | None = None,
    *,
    key: Jwk = AGENT,
    header: Mapping[str, Any] | None = None,
    claims: Mapping[str, Any] | None = None,
) -> str:
    """An open checkout plus a closing hop; `claims` changes the hop's binding claims
    (a value `DROP` removes one)."""
    opened = root() if open_presentation is None else open_presentation
    if content is None:
        content, default_nested = closed_content()
        nested = default_nested if nested is None else nested
    binding = _apply(
        {"sd_hash": hashing.sd_hash(opened), "iat": NOW - 30, "aud": AUD, "nonce": NONCE},
        claims or {},
    )
    hop = sdjwt.build_token(
        header={"typ": sdjwt.TYP_HOP} if header is None else header,
        content=content,
        nested=list(nested or []),
        key=key,
        claims=binding,
    )
    return sdjwt.join_chain(opened, hop)


def unsigned(header: Mapping[str, Any], content: Mapping[str, Any]) -> str:
    """A token whose header names another `alg` (not signable by `sign_jws`)."""
    disclosure = sdjwt.element_disclosure(dict(content))
    payload = {"delegate_payload": [sdjwt.element_placeholder(disclosure)], "_sd_alg": "sha-256"}

    def part(value: object) -> str:
        return b64.encode(json.dumps(value).encode())

    return sdjwt.presentation(
        f"{part(header)}.{part(payload)}.{b64.encode(b'x' * 64)}", [disclosure]
    )


def run(
    text: str,
    *,
    kind: verify.Kind = "checkout",
    expected_aud: str | None = AUD,
    expected_nonce: str | None = NONCE,
    now: int = NOW,
    own: Collection[str] = (KID,),
    root_keys: verify.RootKeys = ROOT_KEYS,
) -> verify.VerifiedChain[Any, Any]:
    return verify.verify_chain(
        text,
        root_keys=root_keys,
        own_root_kids=own,
        kind=kind,
        expected_aud=expected_aud,
        expected_nonce=expected_nonce,
        now=now,
    )


def refused(text: str, code: str, rule: str, **options: Any) -> Ap2Error:
    """Assert the chain is refused with `code` and `rule`, and that the error text
    carries no piece of the chain [Q2]."""
    with pytest.raises(Ap2Error) as excinfo:
        run(text, **options)
    error = excinfo.value
    assert (error.code, error.rule) == (code, rule)
    pieces = {p for part in text.split("~") for p in part.split(".") if len(p) >= 8}
    for shown in (str(error), error.message, repr(error.args)):
        assert not any(piece in shown for piece in pieces)
    return error


# Valid chains.


def test_checkout_chain_built_by_mandates_verifies_with_every_field() -> None:
    opened = mandates.issue_open_checkout(
        [AllowedMerchants(allowed=[Merchant(id="shop-a"), Merchant(id="shop-b")])],
        agent_jwk=keys.public_jwk(AGENT),
        consent_key=CONSENT,
        iat=NOW - 60,
        exp=NOW + 86_400,
    )
    text = mandates.close_checkout(
        opened, agent_key=AGENT, checkout_jwt=CHECKOUT_JWT, aud=AUD, now=NOW, nonce=NONCE
    )
    result = run(text)
    assert result.kind == "checkout"
    assert result.root_kid == KID
    assert result.root_jwt == sdjwt.issuer_jwt(opened)
    assert result.open_presentation == opened
    assert result.final_presentation == text.split("~~")[1]
    assert result.reference == hashing.sd_hash(text.split("~~")[1])
    assert result.agent_jwk == keys.public_jwk(AGENT)
    assert result.agent_kid == keys.kid_of(AGENT)
    assert (result.hop_aud, result.hop_nonce) == (AUD, NONCE)
    assert isinstance(result.closed_content, mandates.ClosedCheckoutContent)
    assert result.closed_content.checkout_jwt == CHECKOUT_JWT
    assert isinstance(result.open_content, mandates.OpenCheckoutContent)
    allowed = result.open_content.constraints[0]
    assert isinstance(allowed, AllowedMerchants)
    assert [m.id for m in allowed.allowed] == ["shop-a", "shop-b"]


def test_payment_chain_built_by_mandates_verifies() -> None:
    pair = mandates.issue_open_pair(
        checkout_constraints=[],
        payment_constraints=[AmountRange(currency="GEL", max=10_000)],
        agent_jwk=keys.public_jwk(AGENT),
        consent_key=CONSENT,
        now=NOW - 60,
        valid_days=7,
    )
    transaction_id = hashing.sd_hash(CHECKOUT_JWT)
    text = mandates.close_payment(
        pair.open_payment,
        agent_key=AGENT,
        transaction_id=transaction_id,
        payee=PAYEE,
        payment_amount=AMOUNT,
        payment_instrument=INSTRUMENT,
        aud=AUD,
        now=NOW,
    )
    result = run(text, kind="payment", expected_nonce=transaction_id)
    assert result.root_jwt_digest == pair.open_payment_jwt_digest
    assert isinstance(result.closed_content, mandates.ClosedPaymentContent)
    assert result.closed_content.payee == PAYEE
    assert result.closed_content.payment_amount == AMOUNT
    assert result.hop_nonce == transaction_id


def test_single_closed_token_verifies_with_no_hop_fields() -> None:
    # The .NET "valid single token" case, and the approval form.
    content, nested = closed_content()
    text = root(content, nested)
    result = run(text, expected_aud=None, expected_nonce=None)
    assert result.open_content is None
    assert result.agent_jwk is None
    assert result.agent_kid is None
    assert (result.open_presentation, result.hop_aud, result.hop_nonce) == (None, None, None)
    assert result.final_presentation == text


def test_approval_token_verifies_as_payment() -> None:
    text = mandates.issue_approval(
        consent_key=CONSENT,
        transaction_id="tx",
        payee=PAYEE,
        payment_amount=AMOUNT,
        payment_instrument=INSTRUMENT,
        now=NOW,
    )
    result = run(text, kind="payment", expected_aud=None, expected_nonce=None)
    assert result.reference == hashing.sd_hash(text)


@pytest.mark.parametrize("typ", ["kb+sd-jwt", "kb-sd-jwt"])
def test_both_hop_types_are_accepted(typ: str) -> None:
    # D4 row 1.
    assert run(chain(header={"typ": typ})).hop_aud == AUD


def test_verify_root_then_verify_rest_equals_verify_chain() -> None:
    text = chain()
    checked_root = verify.verify_root(
        text, root_keys=ROOT_KEYS, own_root_kids={KID}, kind="checkout"
    )
    assert checked_root.root_jwt_digest == hashing.sd_hash(sdjwt.issuer_jwt(text))
    assert checked_root.agent_kid == keys.kid_of(AGENT)
    rest = verify.verify_rest(checked_root, expected_aud=AUD, expected_nonce=NONCE, now=NOW)
    assert rest == run(text)


def test_undisclosed_allowed_entry_is_absent_and_sd_hash_covers_the_shorter_string() -> None:
    # Part 04, 2.8 [N15(a), R8(j)]: the agent leaves out the second payee.
    opened = mandates.issue_open_payment(
        [AllowedPayees(allowed=[PAYEE, Payee(id="shop-b", name="Shop B")])],
        agent_jwk=keys.public_jwk(AGENT),
        consent_key=CONSENT,
        iat=NOW - 60,
        exp=NOW + 3600,
    )
    shorter = "~".join(opened.split("~")[:-2]) + "~"
    assert len(shorter) < len(opened)

    def close(open_presentation: str) -> str:
        return mandates.close_payment(
            open_presentation,
            agent_key=AGENT,
            transaction_id="tx",
            payee=PAYEE,
            payment_amount=AMOUNT,
            payment_instrument=INSTRUMENT,
            aud=AUD,
            now=NOW,
        )

    result = run(close(shorter), kind="payment", expected_nonce="tx")
    assert result.open_presentation == shorter
    assert result.open_content is not None
    constraint = result.open_content.constraints[0]
    assert isinstance(constraint, AllowedPayees)
    assert constraint.allowed == [PAYEE]
    # A hop bound to the full string does not verify once a disclosure is left out.
    full = close(opened)
    hop = full.split("~~")[1]
    refused(sdjwt.join_chain(shorter, hop), INVALID, "hop.sd_hash", kind="payment")


# V1: size and token count.


def test_v1_chain_larger_than_64_kib_is_refused() -> None:
    refused("a" * (verify.MAX_CHAIN_BYTES + 1), INVALID, "chain.size")
    assert run(chain())  # a valid chain is well under the limit


def test_v1_three_tokens_are_refused() -> None:
    text = chain()
    opened, hop = text.split("~~")
    refused(f"{opened}~~{opened}~~{hop}", INVALID, "chain.tokens")


def test_v1_non_ascii_chain_is_refused() -> None:
    refused(chain() + "é", INVALID, "token.format")


# V2: compact JWS with ES256 only [R10].


@pytest.mark.parametrize("position", ["root", "hop"])
@pytest.mark.parametrize(
    ("header", "rule"),
    [
        ({"alg": "none"}, "token.alg"),
        ({"alg": "HS256"}, "token.alg"),
        ({"alg": "ES256", "jwk": keys.public_jwk(AGENT)}, "token.header"),
    ],
    ids=["alg-none", "hs256", "header-jwk"],
)
def test_v2_r10_headers_are_refused(position: str, header: dict[str, Any], rule: str) -> None:
    if position == "root":
        content, _ = closed_content(_sd=DROP, checkout_jwt=CHECKOUT_JWT)
        text = unsigned(header | {"typ": sdjwt.TYP_ROOT, "kid": KID}, content)
    else:
        opened = root()
        content, _ = closed_content(_sd=DROP, checkout_jwt=CHECKOUT_JWT)
        text = sdjwt.join_chain(opened, unsigned(header | {"typ": sdjwt.TYP_HOP}, content))
    refused(text, INVALID, rule)


def test_v2_token_that_is_not_a_jws_is_refused() -> None:
    refused("not-a-token~", INVALID, "token.format")


# V3: disclosures.


def test_v3_more_than_64_disclosures_are_refused() -> None:
    values = [{"id": f"m{i}"} for i in range(64)]
    placeholders, disclosures = sdjwt.conceal_elements(values)
    constraint = {"type": "checkout.allowed_merchants", "allowed": placeholders}
    jwt = root(open_content(constraints=[constraint]), disclosures[:63]).split("~")[0]
    content_disclosure = root(open_content(constraints=[constraint]), disclosures[:63]).split("~")[
        1
    ]
    texts = [content_disclosure, *(d.text for d in disclosures)]
    refused(sdjwt.presentation(jwt, texts), INVALID, "mandate.disclosures")


def test_v3_unused_disclosure_is_refused() -> None:
    content, nested = closed_content()
    extra = sdjwt.element_disclosure("stray")
    refused(root(content, nested) + extra.text + "~", INVALID, "token.disclosures")


def test_v3_two_delegate_payload_elements_are_refused() -> None:
    first = sdjwt.element_disclosure({"vct": mandates.VCT_CHECKOUT})
    second = sdjwt.element_disclosure({"vct": mandates.VCT_CHECKOUT})
    payload = {
        "delegate_payload": [sdjwt.element_placeholder(first), sdjwt.element_placeholder(second)],
        "_sd_alg": "sha-256",
    }
    jwt = sdjwt.sign_jws({"typ": sdjwt.TYP_ROOT, "kid": KID}, payload, CONSENT)
    refused(sdjwt.presentation(jwt, [first, second]), INVALID, "token.delegate_payload")


def test_v3_other_sd_alg_is_refused() -> None:
    disclosure = sdjwt.element_disclosure(closed_content(_sd=DROP, checkout_jwt=CHECKOUT_JWT)[0])
    payload = {"delegate_payload": [sdjwt.element_placeholder(disclosure)], "_sd_alg": "sha-512"}
    jwt = sdjwt.sign_jws({"typ": sdjwt.TYP_ROOT, "kid": KID}, payload, CONSENT)
    refused(sdjwt.presentation(jwt, [disclosure]), INVALID, "token.disclosures")


# V4: no trailing Key Binding JWT [P0(4); D4 row 10].


def test_v4_trailing_key_binding_jwt_is_refused_on_two_tokens() -> None:
    key_binding = sdjwt.sign_jws({"typ": "kb+jwt"}, {"iat": NOW}, AGENT)
    text = chain()
    assert run(text)
    refused(text + key_binding, INVALID, "chain.key_binding")


def test_v4_trailing_key_binding_jwt_is_refused_on_one_token() -> None:
    key_binding = sdjwt.sign_jws({"typ": "kb+jwt"}, {"iat": NOW}, AGENT)
    content, nested = closed_content()
    refused(root(content, nested) + key_binding, INVALID, "chain.key_binding", expected_aud=None)


# V5 to V7: the root.


def test_v5_unknown_root_kid_is_refused() -> None:
    refused(
        chain(root(header={"typ": sdjwt.TYP_ROOT, "kid": "unknown"})),
        errors.AGENT_MISSING_KEY,
        "root.kid",
    )
    refused(chain(root(header={"typ": sdjwt.TYP_ROOT})), errors.AGENT_MISSING_KEY, "root.kid")


def test_v6_root_typ_is_required_only_on_own_roots() -> None:
    text = chain(root(header={"typ": "JWT", "kid": KID}))
    refused(text, INVALID, "root.typ", own={KID})
    assert run(text, own=())


def test_v7_root_signed_by_another_key_is_refused() -> None:
    refused(chain(root(key=OTHER)), INVALID, "root.signature")


# V8 to V13: the hop.


@pytest.mark.parametrize("typ", ["kb+sd-jwt+kb", "kb-sd-jwt+kb", "dc+sd-jwt", "JWT", None])
def test_v8_other_hop_typ_is_refused(typ: str | None) -> None:
    refused(chain(header={} if typ is None else {"typ": typ}), INVALID, "hop.typ")


def test_v9_hop_signed_by_another_key_is_refused() -> None:
    refused(chain(key=OTHER), INVALID, "hop.signature")


def test_v9_open_content_without_cnf_jwk_is_refused() -> None:
    refused(chain(root(open_content(cnf=DROP))), INVALID, "cnf")
    refused(chain(root(open_content(cnf={"kid": "x"}))), INVALID, "cnf")


def test_v10_hop_bound_to_another_open_mandate_is_refused() -> None:
    other = root(open_content(exp=NOW + 7200))
    refused(chain(claims={"sd_hash": hashing.sd_hash(other)}), INVALID, "hop.sd_hash")


def test_v10_hop_bound_by_issuer_jwt_hash_is_refused() -> None:
    opened = root()
    claims = {"sd_hash": DROP, "issuer_jwt_hash": hashing.sd_hash(sdjwt.issuer_jwt(opened))}
    refused(chain(opened, claims=claims), INVALID, "hop.sd_hash")


def test_v11_top_level_cnf_on_hop_is_refused() -> None:
    refused(chain(claims={"cnf": {"jwk": keys.public_jwk(AGENT)}}), INVALID, "cnf")


def test_v11_cnf_in_closed_content_is_refused() -> None:
    content, nested = closed_content(cnf={"jwk": keys.public_jwk(AGENT)})
    refused(chain(content=content, nested=nested), INVALID, "cnf")


def test_v12_wrong_aud_is_refused_with_expected_and_received() -> None:
    error = refused(chain(claims={"aud": "https://other.test"}), INVALID, "hop.aud")
    assert (error.expected, error.received) == (AUD, "https://other.test")


@pytest.mark.parametrize("expected", [AUD, None])
@pytest.mark.parametrize("value", [DROP, "", 7], ids=["absent", "empty", "number"])
def test_v12_missing_aud_is_refused_even_when_not_compared(
    expected: str | None, value: object
) -> None:
    refused(chain(claims={"aud": value}), INVALID, "hop.aud", expected_aud=expected)


def test_v12_none_skips_only_the_aud_comparison() -> None:
    assert run(chain(claims={"aud": "https://other.test"}), expected_aud=None).hop_aud == (
        "https://other.test"
    )


def test_v13_wrong_nonce_is_refused_with_expected_and_received() -> None:
    error = refused(chain(claims={"nonce": "other"}), INVALID, "hop.nonce")
    assert (error.expected, error.received) == (NONCE, "other")


@pytest.mark.parametrize("expected", [NONCE, None])
def test_v13_missing_nonce_is_refused_even_when_not_compared(expected: str | None) -> None:
    refused(chain(claims={"nonce": DROP}), INVALID, "hop.nonce", expected_nonce=expected)


def test_v13_none_skips_only_the_nonce_comparison() -> None:
    assert run(chain(claims={"nonce": "other"}), expected_nonce=None).hop_nonce == "other"


# V14: the chain ends in a closed content.


def test_v14_open_left_unclosed_is_refused() -> None:
    refused(root(), INVALID, "chain.unclosed", expected_aud=None, expected_nonce=None)


def test_v14_hop_carrying_an_open_content_is_refused() -> None:
    # Without cnf (a cnf in the hop content is refused earlier, by V11).
    refused(chain(content=open_content(cnf=DROP), nested=[]), INVALID, "chain.unclosed")


# V15: times.


def test_v15_expired_open_mandate_is_refused_and_skew_is_300_seconds() -> None:
    refused(chain(root(open_content(exp=NOW - 301))), EXPIRED, "time.exp")
    assert run(chain(root(open_content(exp=NOW - 300))))


def test_v15_expired_closed_mandate_is_refused() -> None:
    content, nested = closed_content(exp=NOW - 301)
    refused(chain(content=content, nested=nested), EXPIRED, "time.exp")


def test_v15_future_iat_is_refused_and_skew_is_300_seconds() -> None:
    content, nested = closed_content(iat=NOW + 301)
    refused(chain(content=content, nested=nested), EXPIRED, "time.iat")
    content, nested = closed_content(iat=NOW + 300)
    assert run(chain(content=content, nested=nested))


@pytest.mark.parametrize(
    ("changes", "rule"),
    [
        ({"iat": DROP}, "time.iat"),
        ({"exp": DROP}, "time.exp"),
        ({"exp": str(NOW + 3600)}, "time.exp"),
        ({"iat": True}, "time.iat"),
        ({"iat": float(NOW)}, "time.iat"),
    ],
    ids=["no-iat", "no-exp", "string-exp", "bool-iat", "float-iat"],
)
def test_v15_open_content_times_must_be_integers(changes: dict[str, Any], rule: str) -> None:
    refused(chain(root(open_content(**changes))), EXPIRED, rule)


def test_v15_hop_needs_its_own_iat() -> None:
    refused(chain(claims={"iat": DROP}), EXPIRED, "time.iat")
    refused(chain(claims={"iat": NOW + 301}), EXPIRED, "time.iat")


# V16: vct and content models.


def test_v16_vct_of_another_kind_is_refused() -> None:
    refused(chain(), SCOPE, "vct", kind="payment")
    refused(chain(root(open_content(vct=mandates.VCT_OPEN_PAYMENT))), SCOPE, "vct")


def test_v16_closed_open_order_is_refused() -> None:
    # A closed content as the root of a two-token chain has no cnf to bind the hop.
    content, nested = closed_content(cnf={"jwk": keys.public_jwk(AGENT)})
    refused(chain(root(content, nested)), SCOPE, "vct")


def test_v16_content_that_does_not_parse_is_refused() -> None:
    refused(chain(root(open_content(constraints={"type": "x"}))), SCOPE, "content")
    content, _ = closed_content(_sd=DROP)  # checkout_jwt withheld
    refused(chain(content=content, nested=[]), SCOPE, "content")


# V17: open claims reappear unchanged.


@pytest.mark.parametrize(
    "closed_value",
    [DROP, "shop-b", 1],
    ids=["absent", "changed", "true-becomes-1"],
)
def test_v17_changed_open_claim_is_refused(closed_value: object) -> None:
    open_value: object = True if closed_value == 1 else "shop-a"
    content, nested = closed_content(merchant=closed_value)
    text = chain(root(open_content(merchant=open_value)), content=content, nested=nested)
    refused(text, SCOPE, "claim.merchant")


def test_v17_unchanged_open_claim_passes() -> None:
    content, nested = closed_content(merchant={"id": "shop-a"})
    assert run(chain(root(open_content(merchant={"id": "shop-a"})), content=content, nested=nested))


# V18: checkout_hash.


def test_v18_wrong_checkout_hash_is_refused() -> None:
    content, nested = closed_content(checkout_hash=hashing.sd_hash("another checkout"))
    refused(chain(content=content, nested=nested), SCOPE, "checkout_hash")
    refused(root(content, nested), SCOPE, "checkout_hash", expected_aud=None)


def test_v18_checkout_jwt_in_clear_is_accepted() -> None:
    # The .NET MandateIssuer form (DIFFERENCES.md item 5); the model parses both forms.
    content, _ = closed_content(_sd=DROP, checkout_jwt=CHECKOUT_JWT)
    assert run(chain(content=content, nested=[]))


# Order: the first failure wins.


def test_checks_run_in_order() -> None:
    # Unknown kid (V5) is reported before a bad hop (V8 to V13).
    text = chain(root(header={"typ": sdjwt.TYP_ROOT, "kid": "unknown"}), header={"typ": "JWT"})
    refused(text, errors.AGENT_MISSING_KEY, "root.kid")
    # A bad hop signature (V9) is reported before an expired content (V15).
    content, nested = closed_content(exp=NOW - 1000)
    refused(chain(content=content, nested=nested, key=OTHER), INVALID, "hop.signature")


def test_every_check_has_a_case() -> None:
    names = [name for name in globals() if name.startswith("test_v")]
    for check in range(1, 19):
        assert any(name.startswith(f"test_v{check}_") for name in names), check
