"""Seam 2: RFC 9421 signing and RFC 9530 Content-Digest, checked against published vectors."""

import pytest
from cryptography.hazmat.primitives.asymmetric import ec

from gateway.signing import (
    RESPONSE_COVERAGE,
    Message,
    SignatureError,
    SigningKey,
    UnknownKeyError,
    content_digest,
    sign,
    signature_base,
    verify_response,
)


def test_content_digest_is_sha256_over_the_raw_bytes():
    # Same vector the merchant's ContentDigestTests use.
    assert content_digest(b'{"hello": "world"}') == "sha-256=:X48E9qOokqqrvdts8nOJRJN3OWDUoyWxBf7kbu9DBPE=:"


RFC_REQUEST = Message(
    method="POST",
    authority="example.com",
    path="/foo",
    query="param=Value&Pet=dog",
    headers={
        "date": "Tue, 20 Apr 2021 02:07:55 GMT",
        "content-type": "application/json",
        "content-digest": "sha-512=:WZDPaVn/7XgHaAy8pmojAkGWoRx2UFChF41A2svX+TaPm+AbwAgBWnrIiYllu7BNNyealdVLvRwEmTHWXvJwew==:",
        "content-length": "18",
    },
)


def test_signature_base_matches_the_rfc9421_section_2_5_example():
    base = signature_base(
        RFC_REQUEST,
        ["@method", "@authority", "@path", "content-digest", "content-length", "content-type"],
        {"created": 1618884473, "keyid": "test-key-rsa-pss"},
    )

    assert base == (
        '"@method": POST\n'
        '"@authority": example.com\n'
        '"@path": /foo\n'
        '"content-digest": sha-512=:WZDPaVn/7XgHaAy8pmojAkGWoRx2UFChF41A2svX+TaPm+AbwAgBWnrIiYllu7BNNyealdVLvRwEmTHWXvJwew==:\n'
        '"content-length": 18\n'
        '"content-type": application/json\n'
        '"@signature-params": ("@method" "@authority" "@path" "content-digest" "content-length" "content-type")'
        ';created=1618884473;keyid="test-key-rsa-pss"'
    )


RFC_ED25519_PEM = b"""-----BEGIN PRIVATE KEY-----
MC4CAQAwBQYDK2VwBCIEIJ+DYvh6SEqVTm50DFtMDoQikTmiCqirVv9mWG9qfSnF
-----END PRIVATE KEY-----
"""


def test_ed25519_signature_reproduces_rfc9421_b_2_6():
    key = SigningKey.from_pem(RFC_ED25519_PEM, kid="test-key-ed25519")

    headers = sign(
        key,
        RFC_REQUEST,
        ["date", "@method", "@path", "@authority", "content-type", "content-length"],
        created=1618884473,
        label="sig-b26",
    )

    assert headers == {
        "Signature-Input": 'sig-b26=("date" "@method" "@path" "@authority" "content-type" "content-length")'
        ';created=1618884473;keyid="test-key-ed25519"',
        "Signature": "sig-b26=:wqcAqbmYJ2ji2glfAMaRy4gruYYnx2nEFN2HN6jrnDnQCK1u02Gb04v9EDgwUPiu4A0w6vuQv5lIp5WPpBKRCw==:",
    }


RFC_P256_JWK = {
    "kty": "EC",
    "crv": "P-256",
    "kid": "test-key-ecc-p256",
    "x": "qIVYZVLCrPZHGHjP17CTW0_-D9Lfw0EkjqF7xB4FivA",
    "y": "Mc4nN9LTDOBhfoUeg8Ye9WedFRhnZXZJA12Qp0zZ6F0",
}
RFC_RESPONSE_BODY = b'{"message": "good dog"}'
RFC_RESPONSE_HEADERS = {
    "date": "Tue, 20 Apr 2021 02:07:56 GMT",
    "content-type": "application/json",
    "content-digest": "sha-512=:mEWXIS7MaLRuGgxOBdODa3xqM1XdEvxoYhvlCFJ41QJgJc4GTsPp29l5oGX69wWdXymyU0rjJuahq4l5aGgfLQ==:",
    "content-length": "23",
    "signature-input": 'sig-b24=("@status" "content-type" "content-digest" "content-length");created=1618884473'
    ';keyid="test-key-ecc-p256"',
    "signature": "sig-b24=:wNmSUAhwb5LxtOtOpNa6W5xj067m5hFrj0XQ4fvpaCLx0NKocgPquLgyahnzDnDAUy5eCdlYUEkLIj+32oiasw==:",
}


def test_verify_response_accepts_the_rfc9421_b_2_4_es256_example():
    assert verify_response(200, RFC_RESPONSE_HEADERS, RFC_RESPONSE_BODY, [RFC_P256_JWK]) == "test-key-ecc-p256"


def test_verify_response_rejects_a_body_changed_after_signing():
    with pytest.raises(SignatureError):
        verify_response(200, RFC_RESPONSE_HEADERS, b'{"message": "bad dog"}', [RFC_P256_JWK])


def test_verify_response_reports_an_unknown_kid_so_the_profile_can_be_refetched():
    with pytest.raises(UnknownKeyError):
        verify_response(200, RFC_RESPONSE_HEADERS, RFC_RESPONSE_BODY, [{**RFC_P256_JWK, "kid": "rotated"}])


def test_es256_response_signed_by_another_key_under_the_same_kid_is_rejected():
    forger = SigningKey(ec.generate_private_key(ec.SECP256R1()), kid="test-key-ecc-p256")
    body = b'{"total": 1}'
    headers = {"content-type": "application/json", "content-digest": content_digest(body)}
    headers |= {k.lower(): v for k, v in sign(forger, Message(status=200, headers=headers), list(RESPONSE_COVERAGE), created=1).items()}

    with pytest.raises(SignatureError):
        verify_response(200, headers, body, [RFC_P256_JWK])
    assert verify_response(200, headers, body, [{**forger.public_jwk(), "kid": "test-key-ecc-p256"}]) == "test-key-ecc-p256"
