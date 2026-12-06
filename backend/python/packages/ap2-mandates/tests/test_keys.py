import stat
from pathlib import Path

import pytest
from joserfc import jws

from ap2_mandates import keys
from ap2_mandates.hashing import thumbprint


def test_generate_gives_a_private_p256_jwk() -> None:
    jwk = keys.generate_es256()
    assert set(jwk) == {"kty", "crv", "x", "y", "d"}
    assert keys.is_private(jwk)
    assert keys.kid_of(jwk) == thumbprint(jwk) == keys.to_key(jwk).thumbprint()


def test_public_jwk_never_carries_private_or_unknown_members() -> None:
    jwk = keys.generate_es256() | {"extra": "x"}
    assert set(keys.public_jwk(jwk)) == {"kty", "crv", "x", "y"}
    served = keys.public_jwk(jwk, with_kid=True)
    assert set(served) == {"kty", "crv", "x", "y", "kid", "use", "alg"}
    assert served["kid"] == keys.kid_of(jwk)


def test_save_load_and_load_or_create(tmp_path: Path) -> None:
    path = tmp_path / "keys" / "consent.json"
    created = keys.load_or_create(path)
    assert stat.S_IMODE(path.stat().st_mode) == 0o600
    assert keys.load_or_create(path) == created
    assert keys.load_jwk(path) == created


def test_load_refuses_a_file_that_is_not_a_p256_jwk(tmp_path: Path) -> None:
    path = tmp_path / "bad.json"
    path.write_text('{"kty": "oct", "k": "abc"}', encoding="utf-8")
    with pytest.raises(ValueError, match="P-256"):
        keys.load_jwk(path)


def test_sign_with_private_and_verify_with_public() -> None:
    jwk = keys.generate_es256()
    token = jws.serialize_compact({"alg": "ES256"}, b"payload", keys.to_key(jwk))
    verified = jws.deserialize_compact(token, keys.to_key(keys.public_jwk(jwk)))
    assert verified.payload == b"payload"
