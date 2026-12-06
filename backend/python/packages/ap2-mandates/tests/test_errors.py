import pytest

from ap2_mandates import errors
from ap2_mandates.errors import Ap2Error


def test_error_carries_its_fields() -> None:
    error = Ap2Error(
        errors.MANDATE_INVALID_SIGNATURE,
        errors.RULE_HOP_AUD,
        "hop audience differs",
        expected="https://layer.example",
        received="https://other.example",
    )
    assert (error.code, error.rule) == ("mandate_invalid_signature", "hop.aud")
    assert (error.expected, error.received) == ("https://layer.example", "https://other.example")
    assert str(error) == "hop audience differs"


def test_unknown_code_is_a_programming_error() -> None:
    with pytest.raises(ValueError, match="unknown error code"):
        Ap2Error("made_up_code")


def test_code_list_is_the_frozen_nine() -> None:
    assert len(errors.CODES) == 9
    assert errors.claim_rule("payee") == "claim.payee"
