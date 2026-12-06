import json
from pathlib import Path
from typing import Any

import pytest
from joserfc import jws as jose_jws

from ap2_mandates import b64, checkout_jwt, errors, keys
from ap2_mandates.errors import Ap2Error
from ap2_mandates.keys import Jwk

FIXTURE: dict[str, Any] = json.loads(
    (Path(__file__).parent / "fixtures" / "dotnet" / "checkout.json").read_text(encoding="utf-8")
)
GATEWAY_PUBLIC: dict[str, str] = FIXTURE["inputs"]["gateway_public_jwk"]
GATEWAY_PRIVATE: dict[str, str] = FIXTURE["inputs"]["business_key"]["private_jwk"]

GEORGIAN_CHECKOUT: dict[str, Any] = {
    "id": "chk_ge",
    "currency": "GEL",
    "line_items": [{"id": "li_1", "item": {"title": "მთის თაფლი 0.5 კგ", "price": 1899}}],
    "totals": [{"type": "total", "amount": 1899, "display_text": "18.99 ₾"}],
}


def served() -> dict[str, Any]:
    return json.loads(FIXTURE["checkout_served"])


def unsigned_jws(header: object, payload: object) -> str:
    def part(value: object) -> str:
        return b64.encode(json.dumps(value).encode())

    return f"{part(header)}.{part(payload)}.{b64.encode(b'sig')}"


def refusal(excinfo: pytest.ExceptionInfo[Ap2Error]) -> tuple[str, str | None]:
    return excinfo.value.code, excinfo.value.rule


@pytest.fixture(scope="module")
def other_key() -> Jwk:
    return keys.generate_es256()


# The committed .NET gateway fixture (T07a, R9; D1 row 19).


def test_fixture_checkout_jwt_verifies_under_the_gateway_key() -> None:
    checkout = checkout_jwt.verify_checkout_jwt(FIXTURE["checkout_jwt"], [GATEWAY_PUBLIC])
    assert checkout == json.loads(FIXTURE["canonical_text"])
    assert checkout["id"] == FIXTURE["dotnet_verdict"]["checkout_id"]


def test_attach_reproduces_the_gateway_checkout_jwt_byte_for_byte() -> None:
    checkout = served()
    detached = checkout["ap2"]["merchant_authorization"]
    assert detached == FIXTURE["merchant_authorization"]
    assert checkout_jwt.attach(checkout, detached) == FIXTURE["checkout_jwt"]


def test_canonical_bytes_equal_the_gateway_jcs_bytes() -> None:
    expected = b64.decode(FIXTURE["canonical_b64"])
    assert expected == FIXTURE["canonical_text"].encode("utf-8")
    assert checkout_jwt.canonical_payload(served()) == expected
    assert checkout_jwt.canonical_payload(json.loads(FIXTURE["checkout_text"])) == expected


def test_checkout_hash_equals_the_fixture() -> None:
    assert checkout_jwt.checkout_hash(FIXTURE["checkout_jwt"]) == FIXTURE["checkout_hash"]


@pytest.mark.parametrize(
    "pair", FIXTURE["jcs_numbers"], ids=[pair["input"] for pair in FIXTURE["jcs_numbers"]]
)
def test_jcs_numbers_match_the_gateway(pair: dict[str, str]) -> None:
    checkout = {"n": json.loads(pair["input"])}
    expected = '{"n":' + pair["canonical"] + "}"
    assert checkout_jwt.canonical_payload(checkout) == expected.encode("ascii")


def test_canonical_payload_leaves_out_ap2_only() -> None:
    with_ap2 = GEORGIAN_CHECKOUT | {"ap2": {"merchant_authorization": "x..y"}}
    assert checkout_jwt.canonical_payload(with_ap2) == checkout_jwt.canonical_payload(
        GEORGIAN_CHECKOUT
    )
    nested = {"id": "c", "meta": {"ap2": 1}}
    assert checkout_jwt.canonical_payload(nested) == b'{"id":"c","meta":{"ap2":1}}'


# Signing (the stand-in gateway) and attaching.


def test_sign_merchant_authorization_uses_the_gateway_header() -> None:
    detached = checkout_jwt.sign_merchant_authorization(served(), GATEWAY_PRIVATE)
    protected, payload, signature = detached.split(".")
    assert protected == FIXTURE["header_b64"]
    assert payload == ""
    assert signature
    attached = checkout_jwt.attach(served(), detached)
    assert attached.split(".")[1] == FIXTURE["payload_b64"]
    assert checkout_jwt.verify_checkout_jwt(attached, [GATEWAY_PUBLIC])["id"] == "chk_9f2c1a7e"


def test_sign_merchant_authorization_refuses_a_public_key() -> None:
    with pytest.raises(ValueError, match="private"):
        checkout_jwt.sign_merchant_authorization(GEORGIAN_CHECKOUT, GATEWAY_PUBLIC)


def test_georgian_checkout_round_trips(other_key: Jwk) -> None:
    detached = checkout_jwt.sign_merchant_authorization(GEORGIAN_CHECKOUT, other_key)
    attached = checkout_jwt.attach(GEORGIAN_CHECKOUT | {"ap2": {"x": 1}}, detached)
    result = checkout_jwt.verify_checkout_jwt(attached, [keys.public_jwk(other_key)])
    assert result == GEORGIAN_CHECKOUT


@pytest.mark.parametrize("detached", ["a.b.c", "a..", "..c", "a.c", "a...c", ""])
def test_attach_refuses_a_jws_that_is_not_detached(detached: str) -> None:
    with pytest.raises(ValueError, match="detached"):
        checkout_jwt.attach(GEORGIAN_CHECKOUT, detached)


# Verification refusals.


def test_wrong_key_with_another_kid_is_checkout_kid(other_key: Jwk) -> None:
    with pytest.raises(Ap2Error) as excinfo:
        checkout_jwt.verify_checkout_jwt(
            FIXTURE["checkout_jwt"], [keys.public_jwk(other_key, with_kid=True)]
        )
    assert refusal(excinfo) == (errors.MERCHANT_AUTHORIZATION_INVALID, errors.RULE_CHECKOUT_KID)


def test_empty_key_set_is_checkout_kid() -> None:
    with pytest.raises(Ap2Error) as excinfo:
        checkout_jwt.verify_checkout_jwt(FIXTURE["checkout_jwt"], [])
    assert refusal(excinfo) == (errors.MERCHANT_AUTHORIZATION_INVALID, errors.RULE_CHECKOUT_KID)


def test_wrong_key_under_the_same_kid_is_checkout_signature(other_key: Jwk) -> None:
    impostor = keys.public_jwk(other_key) | {"kid": GATEWAY_PUBLIC["kid"]}
    with pytest.raises(Ap2Error) as excinfo:
        checkout_jwt.verify_checkout_jwt(FIXTURE["checkout_jwt"], [impostor])
    assert refusal(excinfo) == (
        errors.MERCHANT_AUTHORIZATION_INVALID,
        errors.RULE_CHECKOUT_SIGNATURE,
    )


def test_key_without_kid_matches_by_thumbprint(other_key: Jwk) -> None:
    bare = keys.public_jwk(GATEWAY_PUBLIC)
    assert "kid" not in bare
    keyset = [keys.public_jwk(other_key, with_kid=True), {"kty": "RSA", "kid": "r"}, bare]
    assert checkout_jwt.verify_checkout_jwt(FIXTURE["checkout_jwt"], keyset)["id"]


def test_kid_member_wins_over_thumbprint() -> None:
    renamed = GATEWAY_PUBLIC | {"kid": "gateway-2026"}
    with pytest.raises(Ap2Error) as excinfo:
        checkout_jwt.verify_checkout_jwt(FIXTURE["checkout_jwt"], [renamed])
    assert excinfo.value.rule == errors.RULE_CHECKOUT_KID


def test_header_without_kid_is_tried_against_every_key(other_key: Jwk) -> None:
    payload = checkout_jwt.canonical_payload(GEORGIAN_CHECKOUT)
    token = jose_jws.serialize_compact(
        {"alg": "ES256"}, payload, keys.to_key(other_key), algorithms=["ES256"]
    )
    keyset = [GATEWAY_PUBLIC, keys.public_jwk(other_key, with_kid=True)]
    assert checkout_jwt.verify_checkout_jwt(token, keyset) == GEORGIAN_CHECKOUT


def test_tampered_payload_is_checkout_signature() -> None:
    header, _, signature = FIXTURE["checkout_jwt"].split(".")
    changed = dict(json.loads(FIXTURE["canonical_text"])) | {"id": "chk_other"}
    token = f"{header}.{b64.encode(checkout_jwt.canonical_payload(changed))}.{signature}"
    with pytest.raises(Ap2Error) as excinfo:
        checkout_jwt.verify_checkout_jwt(token, [GATEWAY_PUBLIC])
    assert excinfo.value.rule == errors.RULE_CHECKOUT_SIGNATURE


@pytest.mark.parametrize(
    ("header", "rule"),
    [
        ({"alg": "none", "kid": GATEWAY_PUBLIC["kid"]}, errors.RULE_TOKEN_ALG),
        ({"alg": "HS256", "kid": GATEWAY_PUBLIC["kid"]}, errors.RULE_TOKEN_ALG),
        ({"alg": "ES256", "jwk": GATEWAY_PUBLIC}, errors.RULE_TOKEN_HEADER),
        ({"alg": "ES256", "kid": 7}, errors.RULE_TOKEN_HEADER),
    ],
    ids=["alg-none", "hs256", "own-jwk", "kid-not-string"],
)
def test_bad_headers_are_refused(header: dict[str, object], rule: str) -> None:
    token = unsigned_jws(header, {"id": "chk"})
    with pytest.raises(Ap2Error) as excinfo:
        checkout_jwt.verify_checkout_jwt(token, [GATEWAY_PUBLIC])
    assert refusal(excinfo) == (errors.MERCHANT_AUTHORIZATION_INVALID, rule)


def test_alg_none_with_empty_signature_is_refused() -> None:
    token = unsigned_jws({"alg": "none"}, {"id": "chk"}).rsplit(".", 1)[0] + "."
    with pytest.raises(Ap2Error) as excinfo:
        checkout_jwt.verify_checkout_jwt(token, [GATEWAY_PUBLIC])
    assert excinfo.value.code == errors.MERCHANT_AUTHORIZATION_INVALID


def test_detached_form_is_not_a_checkout_jwt() -> None:
    with pytest.raises(Ap2Error) as excinfo:
        checkout_jwt.verify_checkout_jwt(FIXTURE["merchant_authorization"], [GATEWAY_PUBLIC])
    assert refusal(excinfo) == (errors.MERCHANT_AUTHORIZATION_INVALID, errors.RULE_TOKEN_FORMAT)
