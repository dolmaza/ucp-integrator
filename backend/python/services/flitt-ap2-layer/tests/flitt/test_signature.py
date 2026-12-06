"""Flitt signature recipe: one test per rule, values computed in the test (no fixed vector)."""

import hashlib
import hmac

import pytest

from flitt_ap2_layer.flitt import signature
from flitt_ap2_layer.flitt.signature import build_signature, verify_signature

SECRET = "unit-test-secret"


def sha1(text: str) -> str:
    return hashlib.sha1(text.encode("utf-8")).hexdigest()  # noqa: S324 - Flitt's algorithm


def test_secret_comes_first_and_values_join_with_pipes() -> None:
    assert build_signature({"a": "x"}, SECRET) == sha1(f"{SECRET}|x")


def test_values_are_sorted_by_parameter_name_not_insertion_order() -> None:
    params = {"order_id": "o-1", "amount": 1000, "currency": "GEL"}
    assert build_signature(params, SECRET) == sha1(f"{SECRET}|1000|GEL|o-1")


def test_sorting_is_by_name_not_by_value() -> None:
    params = {"a": "zzz", "b": "aaa"}
    assert build_signature(params, SECRET) == sha1(f"{SECRET}|zzz|aaa")


def test_empty_and_absent_values_are_left_out_with_their_separator() -> None:
    params = {"a": "1", "b": "", "c": None, "d": "4"}
    assert build_signature(params, SECRET) == sha1(f"{SECRET}|1|4")


def test_zero_is_kept_as_int_and_as_text() -> None:
    assert build_signature({"a": 0, "b": "0", "c": "x"}, SECRET) == sha1(f"{SECRET}|0|0|x")


def test_signature_parameter_is_left_out() -> None:
    params = {"a": "1", "signature": "abc"}
    assert build_signature(params, SECRET) == sha1(f"{SECRET}|1")


def test_response_signature_string_is_left_out() -> None:
    params = {"a": "1", "response_signature_string": "test|**|1"}
    assert build_signature(params, SECRET) == sha1(f"{SECRET}|1")


def test_output_is_lowercase_hex_of_forty_characters() -> None:
    value = build_signature({"a": "1"}, SECRET)
    assert len(value) == 40
    assert value == value.lower()
    int(value, 16)


def callback(**overrides: object) -> dict[str, object]:
    body: dict[str, object] = {
        "order_id": "gaia26-save-abc",
        "merchant_id": 1549901,
        "order_status": "approved",
        "amount": 100,
        "currency": "GEL",
        "actual_amount": 0,
        "payment_id": 123456,
        "response_signature_string": "**|0|100|...",
    }
    body["signature"] = build_signature(body, SECRET)
    body.update(overrides)
    return body


def test_a_correct_callback_signature_verifies() -> None:
    assert verify_signature(callback(), SECRET)


@pytest.mark.parametrize(
    "overrides",
    [
        {"amount": 10000},
        {"order_status": "declined"},
        {"order_id": "gaia26-save-other"},
        {"extra": "added"},
    ],
)
def test_a_tampered_callback_is_refused(overrides: dict[str, object]) -> None:
    assert not verify_signature(callback(**overrides), SECRET)


def test_a_callback_signed_with_another_secret_is_refused() -> None:
    assert not verify_signature(callback(), "another-secret")


@pytest.mark.parametrize("bad", [None, "", 12, "0" * 40])
def test_a_missing_or_malformed_signature_is_refused(bad: object) -> None:
    assert not verify_signature(callback(signature=bad), SECRET)


def test_an_uppercase_signature_is_refused() -> None:
    body = callback()
    body["signature"] = str(body["signature"]).upper()
    assert not verify_signature(body, SECRET)


def test_check_uses_constant_time_compare(monkeypatch: pytest.MonkeyPatch) -> None:
    calls: list[tuple[bytes, bytes]] = []
    real_compare = hmac.compare_digest

    def spy(a: bytes, b: bytes) -> bool:
        calls.append((a, b))
        return real_compare(a, b)

    monkeypatch.setattr(signature.hmac, "compare_digest", spy)
    assert verify_signature(callback(), SECRET)
    assert len(calls) == 1
