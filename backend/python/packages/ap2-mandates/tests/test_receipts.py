import json

import pytest

from ap2_mandates import b64, keys, receipts, sdjwt
from ap2_mandates.keys import Jwk
from ap2_mandates.receipts import ErrorReceipt, PaymentReceipt, RefundRecord

ISSUER = "https://layer.test"
IAT = 1767225600


@pytest.fixture(scope="module")
def receipt_key() -> Jwk:
    return keys.generate_es256()


@pytest.fixture(scope="module")
def consent_key() -> Jwk:
    return keys.generate_es256()


@pytest.fixture(scope="module")
def jwks(receipt_key: Jwk, consent_key: Jwk) -> list[Jwk]:
    return [
        keys.public_jwk(consent_key, with_kid=True),
        keys.public_jwk(receipt_key, with_kid=True),
    ]


def payment_receipt() -> PaymentReceipt:
    return PaymentReceipt(
        status=receipts.STATUS_SUCCESS,
        iss=ISSUER,
        iat=IAT,
        reference="ref",
        payment_id="pay_1",
        psp_confirmation_id="1234567",
        network_confirmation_id="rrn-1",
        jti="pay_1",
        transaction_id="tx",
        amount=8000,
        currency="GEL",
        payee_id="mock-gateway-a.localhost",
        simulated=False,
    )


def error_receipt(reference: str | None = "ref") -> ErrorReceipt:
    return ErrorReceipt(
        iss=ISSUER,
        iat=IAT,
        error="mandate_scope_mismatch",
        error_description="amount above the limit",
        reference=reference,
        payment_id="pr_1",
    )


def refund_record() -> RefundRecord:
    return RefundRecord(
        iss=ISSUER,
        iat=IAT,
        jti="rf_1",
        payment_id="pay_1",
        reference="ref",
        amount=1000,
        currency="GEL",
        status=receipts.STATUS_PENDING,
        simulated=True,
    )


def parts(token: str) -> tuple[dict[str, object], dict[str, object]]:
    header, payload, _ = token.split(".")
    return json.loads(b64.decode(header)), json.loads(b64.decode(payload))


@pytest.mark.parametrize("claims", [payment_receipt(), error_receipt(), refund_record()])
def test_sign_then_verify_round_trips(
    claims: receipts.Receipt, receipt_key: Jwk, jwks: list[Jwk]
) -> None:
    token = receipts.sign_receipt(claims, receipt_key=receipt_key)
    verified = receipts.verify_receipt(token, jwks)
    assert type(verified) is type(claims)
    assert verified == claims


def test_header_is_es256_receipt_kid_and_typ_jwt(receipt_key: Jwk) -> None:
    header, _ = parts(receipts.sign_receipt(payment_receipt(), receipt_key=receipt_key))
    assert header == {"alg": "ES256", "kid": keys.kid_of(receipt_key), "typ": "JWT"}


def test_payment_receipt_claims_drop_none(receipt_key: Jwk) -> None:
    claims = payment_receipt().model_copy(
        update={"psp_confirmation_id": None, "network_confirmation_id": None}
    )
    _, payload = parts(receipts.sign_receipt(claims, receipt_key=receipt_key))
    assert "psp_confirmation_id" not in payload
    assert "error" not in payload
    assert payload["status"] == "Success"
    assert payload["jti"] == "pay_1"


def test_error_receipt_has_only_its_claims(receipt_key: Jwk) -> None:
    _, payload = parts(receipts.sign_receipt(error_receipt(), receipt_key=receipt_key))
    assert set(payload) == {
        "status",
        "iss",
        "iat",
        "error",
        "error_description",
        "reference",
        "payment_id",
    }
    assert payload["status"] == "Error"


def test_error_receipt_without_reference_omits_it(receipt_key: Jwk, jwks: list[Jwk]) -> None:
    token = receipts.sign_receipt(error_receipt(reference=None), receipt_key=receipt_key)
    _, payload = parts(token)
    assert "reference" not in payload
    verified = receipts.verify_receipt(token, jwks)
    assert isinstance(verified, ErrorReceipt)
    assert verified.reference is None


def test_refund_record_carries_type_refund(receipt_key: Jwk) -> None:
    _, payload = parts(receipts.sign_receipt(refund_record(), receipt_key=receipt_key))
    assert payload["type"] == "refund"


def test_receipt_does_not_verify_under_the_consent_key(receipt_key: Jwk, consent_key: Jwk) -> None:
    token = receipts.sign_receipt(payment_receipt(), receipt_key=receipt_key)
    with pytest.raises(ValueError, match="kid"):
        receipts.verify_receipt(token, [keys.public_jwk(consent_key, with_kid=True)])
    impostor = keys.public_jwk(consent_key) | {"kid": keys.kid_of(receipt_key)}
    with pytest.raises(ValueError, match="signature"):
        receipts.verify_receipt(token, [impostor])


def test_consent_signed_token_is_not_a_receipt(consent_key: Jwk, jwks: list[Jwk]) -> None:
    mandate_root = sdjwt.build_root({"x": 1}, [], key=consent_key)
    with pytest.raises(ValueError):
        receipts.verify_receipt(sdjwt.issuer_jwt(mandate_root), jwks)


def test_tampered_receipt_is_refused(receipt_key: Jwk, jwks: list[Jwk]) -> None:
    token = receipts.sign_receipt(payment_receipt(), receipt_key=receipt_key)
    header, _, signature = token.split(".")
    changed = payment_receipt().model_dump(exclude_none=True) | {"amount": 1}
    forged = f"{header}.{b64.encode(json.dumps(changed).encode())}.{signature}"
    with pytest.raises(ValueError, match="signature"):
        receipts.verify_receipt(forged, jwks)


@pytest.mark.parametrize(
    "header",
    [{"alg": "none", "typ": "JWT"}, {"alg": "HS256", "typ": "JWT"}],
    ids=["alg-none", "hs256"],
)
def test_other_algs_are_refused(header: dict[str, str], jwks: list[Jwk]) -> None:
    head = b64.encode(json.dumps(header | {"kid": jwks[1]["kid"]}).encode())
    body = b64.encode(json.dumps(payment_receipt().model_dump(exclude_none=True)).encode())
    with pytest.raises(ValueError, match="token.alg"):
        receipts.verify_receipt(f"{head}.{body}.{b64.encode(b'sig')}", jwks)


def test_claims_that_fit_no_model_are_refused(receipt_key: Jwk, jwks: list[Jwk]) -> None:
    token = sdjwt.sign_jws(
        {"kid": keys.kid_of(receipt_key), "typ": "JWT"}, {"status": "Success"}, receipt_key
    )
    with pytest.raises(ValueError):
        receipts.verify_receipt(token, jwks)


def test_sign_refuses_a_public_key(receipt_key: Jwk) -> None:
    with pytest.raises(ValueError):
        receipts.sign_receipt(payment_receipt(), receipt_key=keys.public_jwk(receipt_key))


# References.


def test_chain_reference_is_the_hash_of_the_last_token(consent_key: Jwk) -> None:
    open_token = sdjwt.build_root({"open": True}, [], key=consent_key)
    closed_token = sdjwt.build_root({"closed": True}, [], key=consent_key)
    chain = sdjwt.join_chain(open_token, closed_token)
    assert receipts.chain_reference(chain) == receipts.reference_of(closed_token)
    assert receipts.chain_reference(closed_token) == receipts.reference_of(closed_token)


@pytest.mark.parametrize("chain", ["", "not a token", "a.b.c~", "~~", "ა.ბ.გ~"])
def test_chain_reference_is_none_when_a_token_does_not_parse(chain: str) -> None:
    assert receipts.chain_reference(chain) is None


def test_chain_reference_is_none_when_the_open_token_is_broken(consent_key: Jwk) -> None:
    closed_token = sdjwt.build_root({"closed": True}, [], key=consent_key)
    assert receipts.chain_reference("garbage~~" + closed_token) is None
