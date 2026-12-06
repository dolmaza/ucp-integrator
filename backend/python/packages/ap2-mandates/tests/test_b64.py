import pytest

from ap2_mandates import b64


def test_round_trip_without_padding() -> None:
    for data in (b"", b"f", b"fo", b"foo", bytes(range(256))):
        text = b64.encode(data)
        assert "=" not in text
        assert b64.decode(text) == data


@pytest.mark.parametrize("bad", ["Zg==", "Zm9v+", "Zm9v/", "a", "Zm 9v", "Zm9v\n"])
def test_decode_refuses_padding_and_other_alphabets(bad: str) -> None:
    with pytest.raises(ValueError, match="base64url"):
        b64.decode(bad)
