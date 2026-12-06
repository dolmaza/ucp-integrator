import pytest

from ap2_mandates import hashing


def test_sd_hash_matches_rfc_9901_example() -> None:
    # RFC 9901, section 4.2.3: the digest of this disclosure.
    disclosure = "WyI2cU1RdlJMNWhhaiIsICJmYW1pbHlfbmFtZSIsICJNw7ZiaXVzIl0"
    assert hashing.sd_hash(disclosure) == "uutlBuYeMDyjLLTpf6Jxi7yNkEF35jdyWMn9U7b_RYY"


def test_sd_hash_refuses_other_algorithms_and_non_ascii() -> None:
    with pytest.raises(ValueError, match="unsupported"):
        hashing.sd_hash("abc", "sha-512")
    with pytest.raises(UnicodeEncodeError):
        hashing.sd_hash("ö")


def test_thumbprint_ignores_extra_members_and_order() -> None:
    jwk = {
        "kty": "EC",
        "crv": "P-256",
        "x": "f83OJ3D2xF1Bg8vub9tLe1gHMzV76e8Tus9uPHvRVEU",
        "y": "x_FEzRu9m36HLN_tue659LNpXW6pCyStikYjKIWI5a0",
    }
    shuffled = {
        "y": jwk["y"],
        "d": "private",
        "kid": "x",
        "x": jwk["x"],
        "crv": "P-256",
        "kty": "EC",
    }
    assert hashing.thumbprint(jwk) == hashing.thumbprint(shuffled)
    assert len(hashing.thumbprint(jwk)) == 43


@pytest.mark.parametrize(
    "jwk",
    [
        {"kty": "RSA", "n": "x", "e": "AQAB"},
        {"kty": "EC", "crv": "P-384", "x": "a", "y": "b"},
        {"kty": "EC", "crv": "P-256", "x": "a"},
    ],
)
def test_thumbprint_refuses_other_keys(jwk: dict[str, str]) -> None:
    with pytest.raises((ValueError, KeyError)):
        hashing.thumbprint(jwk)
