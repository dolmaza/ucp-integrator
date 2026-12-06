"""Real answers of Flitt's public test merchant, saved by the sandbox proof on 6 December 2026.

Only answers without a saved-card token are parsed here: a fixture that held a token was
masked before saving, so its signature no longer verifies.
"""

import json
from pathlib import Path
from urllib.parse import parse_qsl

import pytest

from flitt_ap2_layer.flitt.models import (
    ChargeOutcome,
    FlittRejected,
    ReverseOutcome,
    parse_charge,
    parse_reverse,
    parse_status,
)
from flitt_ap2_layer.flitt.signature import verify_signature

FIXTURES = Path(__file__).resolve().parents[1] / "fixtures" / "flitt"
TEST_SECRET = "test"  # Flitt's published secret of the public test merchant


def saved(step: str) -> tuple[dict[str, str | int], bytes]:
    request = json.loads((FIXTURES / f"{step}.request.json").read_text(encoding="utf-8"))
    answer = json.loads((FIXTURES / f"{step}.response.json").read_text(encoding="utf-8"))
    return request["body"]["request"], json.dumps(answer["body"]).encode()


def test_status_of_an_order_never_sent_is_not_found() -> None:
    sent, body = saved("unknown-order")
    result = parse_status(body, secret=TEST_SECRET, order_id=str(sent["order_id"]))
    assert result.outcome is ChargeOutcome.NOT_FOUND
    assert result.response_code == "1018"


def test_second_charge_with_a_used_order_id_is_rejected_with_1013() -> None:
    sent, body = saved("duplicate-order")
    with pytest.raises(FlittRejected) as caught:
        parse_charge(
            body, secret=TEST_SECRET, order_id=str(sent["order_id"]), amount=int(sent["amount"])
        )
    assert caught.value.code == "1013"


@pytest.mark.parametrize("step", ["refund", "partial-refund", "duplicate-reverse"])
def test_signed_reverse_answers_verify_and_mean_done(step: str) -> None:
    sent, body = saved(step)
    result = parse_reverse(
        body,
        secret=TEST_SECRET,
        order_id=str(sent["order_id"]),
        reverse_id=str(sent["reverse_id"]),
    )
    assert result.outcome is ReverseOutcome.DONE


def test_a_reverse_answer_with_a_changed_field_fails_its_signature() -> None:
    sent, body = saved("refund")
    changed = body.replace(b'"reversal_amount": "100"', b'"reversal_amount": "999"')
    assert changed != body
    with pytest.raises(Exception, match="(?i)signature"):
        parse_reverse(
            changed,
            secret=TEST_SECRET,
            order_id=str(sent["order_id"]),
            reverse_id=str(sent["reverse_id"]),
        )


def test_real_browser_return_post_verifies_and_a_changed_field_does_not() -> None:
    """The form Flitt made the browser post to `response_url` after the card save."""
    text = (FIXTURES / "callback-001-return.txt").read_text(encoding="utf-8")
    fields = dict(parse_qsl(text, keep_blank_values=True))
    assert fields["order_status"] == "approved"
    assert verify_signature(fields, TEST_SECRET)
    assert not verify_signature(fields | {"amount": "999"}, TEST_SECRET)
