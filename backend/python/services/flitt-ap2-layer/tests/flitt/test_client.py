"""The real Flitt client against `httpx2.MockTransport`: request shape and answer mapping.

Answer shapes follow the research note until T05 saves real answers; a fixture test then feeds
the saved bytes to `parse_charge`, `parse_status` or `parse_reverse` directly.
"""

import json
from collections.abc import Callable, Mapping, MutableMapping, Sequence

import httpx2
import pytest
from structlog.testing import capture_logs

from flitt_ap2_layer.flitt import (
    ChargeOutcome,
    FlittBadAnswer,
    FlittClient,
    FlittRejected,
    FlittUnknown,
    FlittUnreachable,
    ReverseOutcome,
)
from flitt_ap2_layer.flitt.signature import build_signature, verify_signature

pytestmark = pytest.mark.anyio

SECRET = "client-test-secret-7f3a"
MERCHANT = 1549901
RECTOKEN = "rt-0123456789abcdef0123456789abcdef0123456789"
ORDER = "gaia26-pay-0001"
BASE = "https://pay.flitt.test"

Handler = Callable[[httpx2.Request], httpx2.Response]


def signed(fields: Mapping[str, object], *, wrap: bool = True, secret: str = SECRET) -> bytes:
    body = {**fields, "signature": build_signature(fields, secret)}
    return json.dumps({"response": body} if wrap else body).encode()


def approved(**overrides: object) -> dict[str, object]:
    fields: dict[str, object] = {
        "order_id": ORDER,
        "merchant_id": MERCHANT,
        "order_status": "approved",
        "response_status": "success",
        "amount": 1500,
        "currency": "GEL",
        "payment_id": 987654,
        "rrn": "123456789012",
        "approval_code": "A1B2C3",
        "rectoken": RECTOKEN,
        "masked_card": "444455XXXXXX6666",
    }
    fields.update(overrides)
    return fields


def make_client(
    handler: Handler, *, callback_base_url: str = "https://tunnel.example"
) -> tuple[FlittClient, list[httpx2.Request]]:
    seen: list[httpx2.Request] = []

    def record(request: httpx2.Request) -> httpx2.Response:
        seen.append(request)
        return handler(request)

    http = httpx2.AsyncClient(transport=httpx2.MockTransport(record))
    client = FlittClient(
        http=http,
        base_url=BASE,
        merchant_id=MERCHANT,
        secret_key=SECRET,
        public_base_url="http://localhost:8000/",
        callback_base_url=callback_base_url,
    )
    return client, seen


def answer(body: bytes, status: int = 200) -> Handler:
    return lambda request: httpx2.Response(status, content=body)


def sent(request: httpx2.Request) -> dict[str, object]:
    data = json.loads(request.content)
    assert set(data) == {"request"}
    return data["request"]


async def charge(client: FlittClient, amount: int = 1500):
    return await client.recurring(order_id=ORDER, amount=amount, rectoken=RECTOKEN)


# -- request shape -------------------------------------------------------------


async def test_charge_request_shape_and_signature() -> None:
    client, seen = make_client(answer(signed(approved())))
    await charge(client)
    (request,) = seen
    assert request.method == "POST"
    assert str(request.url) == f"{BASE}/api/recurring"
    body = sent(request)
    assert {k: v for k, v in body.items() if k != "signature"} == {
        "order_id": ORDER,
        "merchant_id": MERCHANT,
        "order_desc": "GAIA hackathon demo",
        "amount": 1500,
        "currency": "GEL",
        "rectoken": RECTOKEN,
        "server_callback_url": "https://tunnel.example/flitt/callback",
    }
    assert verify_signature(body, SECRET)
    timeout = request.extensions["timeout"]
    assert timeout["connect"] == 2.0
    assert timeout["read"] == 5.0


async def test_no_callback_base_url_leaves_the_field_out() -> None:
    client, seen = make_client(answer(signed(approved())), callback_base_url="")
    await charge(client)
    assert "server_callback_url" not in sent(seen[0])


async def test_save_order_request_and_answer() -> None:
    body = json.dumps(
        {
            "response": {
                "response_status": "success",
                "checkout_url": "https://pay.flitt.test/merchants/x/default/index.html?token=t",
                "payment_id": "55",
            }
        }
    ).encode()
    client, seen = make_client(answer(body))
    order = await client.create_save_order("gaia26-save-0001")
    assert order.checkout_url is not None and order.checkout_url.startswith("https://")
    assert order.order_id == "gaia26-save-0001"
    assert not order.simulated
    request = seen[0]
    assert str(request.url) == f"{BASE}/api/checkout/url"
    sent_body = sent(request)
    assert sent_body["amount"] == 100
    assert sent_body["required_rectoken"] == "Y"
    assert sent_body["verification"] == "Y"
    assert sent_body["lifetime"] == 1800
    assert sent_body["response_url"] == "http://localhost:8000/card/return"
    assert verify_signature(sent_body, SECRET)
    assert request.extensions["timeout"]["read"] == 10.0


async def test_save_order_without_checkout_url_is_a_bad_answer() -> None:
    client, _ = make_client(answer(json.dumps({"response_status": "success"}).encode()))
    with pytest.raises(FlittBadAnswer):
        await client.create_save_order("gaia26-save-0002")


async def test_status_request_shape_and_read_timeout_override() -> None:
    client, seen = make_client(answer(signed(approved())))
    await client.status(ORDER, read_timeout=2.5)
    request = seen[0]
    assert str(request.url) == f"{BASE}/api/status/order_id"
    body = sent(request)
    assert set(body) == {"order_id", "merchant_id", "signature"}
    assert verify_signature(body, SECRET)
    assert request.extensions["timeout"]["read"] == 2.5


async def test_reverse_request_shape() -> None:
    fields = {"order_id": ORDER, "reverse_id": "rf-1", "reverse_status": "approved"}
    client, seen = make_client(answer(signed(fields)))
    await client.reverse(order_id=ORDER, amount=500, reverse_id="rf-1")
    request = seen[0]
    assert str(request.url) == f"{BASE}/api/reverse/order_id"
    body = sent(request)
    assert {k: v for k, v in body.items() if k != "signature"} == {
        "order_id": ORDER,
        "merchant_id": MERCHANT,
        "amount": 500,
        "currency": "GEL",
        "reverse_id": "rf-1",
    }
    assert verify_signature(body, SECRET)


# -- charge outcomes -------------------------------------------------------------


@pytest.mark.parametrize("wrap", [True, False])
async def test_approved_with_and_without_response_wrapper(wrap: bool) -> None:
    client, _ = make_client(answer(signed(approved(), wrap=wrap)))
    result = await charge(client)
    assert result.outcome is ChargeOutcome.APPROVED
    assert result.payment_id == "987654"
    assert result.rrn == "123456789012"
    assert result.approval_code == "A1B2C3"
    assert result.mismatch is None
    assert not result.simulated


@pytest.mark.parametrize(
    ("order_status", "outcome"),
    [
        ("declined", ChargeOutcome.DECLINED),
        ("expired", ChargeOutcome.DECLINED),
        ("processing", ChargeOutcome.PENDING),
        ("created", ChargeOutcome.PENDING),
        ("reversed", ChargeOutcome.NEEDS_REVIEW),
        ("something_new", ChargeOutcome.NEEDS_REVIEW),
        (None, ChargeOutcome.NEEDS_REVIEW),
    ],
)
async def test_order_status_mapping(order_status: str | None, outcome: ChargeOutcome) -> None:
    client, _ = make_client(answer(signed(approved(order_status=order_status))))
    result = await charge(client)
    assert result.outcome is outcome
    assert result.order_status == order_status


async def test_amount_as_text_in_the_answer_still_matches() -> None:
    client, _ = make_client(answer(signed(approved(amount="1500"))))
    assert (await charge(client)).outcome is ChargeOutcome.APPROVED


async def test_amount_mismatch_needs_review_with_one_error_line() -> None:
    client, _ = make_client(answer(signed(approved(amount=1501))))
    with capture_logs() as logs:
        result = await charge(client)
    assert result.outcome is ChargeOutcome.NEEDS_REVIEW
    assert result.mismatch == "amount"
    assert [e["log_level"] for e in logs] == ["error"]


async def test_order_id_mismatch_needs_review() -> None:
    client, _ = make_client(answer(signed(approved(order_id="gaia26-pay-other"))))
    result = await charge(client)
    assert result.outcome is ChargeOutcome.NEEDS_REVIEW
    assert result.mismatch == "order_id"


async def test_error_code_answer_raises_rejected() -> None:
    body = json.dumps(
        {
            "response": {
                "response_status": "failure",
                "error_code": 1016,
                "error_message": "Merchant not found",
                "request_id": "r1",
            }
        }
    ).encode()
    client, _ = make_client(answer(body))
    with pytest.raises(FlittRejected) as caught:
        await charge(client)
    assert caught.value.code == "1016"
    assert caught.value.message == "Merchant not found"


async def test_duplicate_order_id_answer_raises_rejected_1013() -> None:
    # Shape from research note 12, A2 (error code 1013).
    body = json.dumps(
        {
            "response": {
                "response_status": "failure",
                "error_code": 1013,
                "error_message": f"Duplicate order {ORDER} for merchant {MERCHANT}",
                "request_id": "abc123",
            }
        }
    ).encode()
    client, _ = make_client(answer(body))
    with pytest.raises(FlittRejected) as caught:
        await charge(client)
    assert caught.value.code == "1013"


async def test_a_4xx_with_an_error_code_is_rejected() -> None:
    body = json.dumps({"response_status": "failure", "error_code": 1008}).encode()
    client, _ = make_client(answer(body, status=400))
    with pytest.raises(FlittRejected):
        await charge(client)


async def test_a_4xx_success_body_is_a_bad_answer() -> None:
    client, _ = make_client(answer(signed(approved()), status=404))
    with pytest.raises(FlittBadAnswer):
        await charge(client)


async def test_failure_without_error_code_is_a_bad_answer() -> None:
    client, _ = make_client(answer(json.dumps({"response_status": "failure"}).encode()))
    with pytest.raises(FlittBadAnswer):
        await charge(client)


async def test_rejected_text_never_echoes_the_rectoken() -> None:
    body = json.dumps(
        {"response_status": "failure", "error_code": 1034, "error_message": f"bad {RECTOKEN}"}
    ).encode()
    client, _ = make_client(answer(body))
    with pytest.raises(FlittRejected) as caught:
        await charge(client)
    assert RECTOKEN not in str(caught.value)
    assert RECTOKEN not in caught.value.message


@pytest.mark.parametrize("body", [b"<html>oops</html>", b"", b"[1, 2]", b'"text"'])
async def test_not_json_or_not_an_object_is_a_bad_answer(body: bytes) -> None:
    client, _ = make_client(answer(body))
    with pytest.raises(FlittBadAnswer) as caught:
        await charge(client)
    assert isinstance(caught.value, FlittUnknown)


async def test_bad_answer_signature_is_a_bad_answer() -> None:
    client, _ = make_client(answer(signed(approved(), secret="wrong-secret")))
    with pytest.raises(FlittBadAnswer):
        await charge(client)


async def test_missing_answer_signature_is_a_bad_answer() -> None:
    client, _ = make_client(answer(json.dumps({"response": approved()}).encode()))
    with pytest.raises(FlittBadAnswer):
        await charge(client)


async def test_http_500_is_unknown_not_bad_answer() -> None:
    client, _ = make_client(answer(signed(approved()), status=500))
    with pytest.raises(FlittUnknown) as caught:
        await charge(client)
    assert type(caught.value) is FlittUnknown


def raising(exc: Exception) -> Handler:
    def handler(request: httpx2.Request) -> httpx2.Response:
        raise exc

    return handler


async def test_read_timeout_is_unknown() -> None:
    client, _ = make_client(raising(httpx2.ReadTimeout("read timed out")))
    with pytest.raises(FlittUnknown) as caught:
        await charge(client)
    assert type(caught.value) is FlittUnknown


async def test_connect_timeout_is_unknown_not_unreachable() -> None:
    client, _ = make_client(raising(httpx2.ConnectTimeout("connect timed out")))
    with pytest.raises(FlittUnknown):
        await charge(client)


async def test_refused_connection_is_unreachable() -> None:
    client, _ = make_client(raising(httpx2.ConnectError("connection refused")))
    with pytest.raises(FlittUnreachable):
        await charge(client)


async def test_connection_broken_after_sending_is_unknown() -> None:
    client, _ = make_client(raising(httpx2.RemoteProtocolError("server disconnected")))
    with pytest.raises(FlittUnknown):
        await charge(client)


# -- status --------------------------------------------------------------------


async def test_status_returns_the_saved_card_fields() -> None:
    fields = approved(order_id="gaia26-save-9", amount=100, rectoken_lifetime="01.12.2028 00:00:00")
    client, _ = make_client(answer(signed(fields)))
    result = await client.status("gaia26-save-9", expected_amount=100)
    assert result.outcome is ChargeOutcome.APPROVED
    assert result.card is not None
    assert result.card.rectoken == RECTOKEN
    assert result.card.masked_card == "444455XXXXXX6666"
    assert result.card.rectoken_lifetime == "01.12.2028 00:00:00"
    assert RECTOKEN not in repr(result)


async def test_status_expected_amount_mismatch_needs_review() -> None:
    client, _ = make_client(answer(signed(approved())))
    result = await client.status(ORDER, expected_amount=999)
    assert result.outcome is ChargeOutcome.NEEDS_REVIEW


async def test_status_order_not_found_is_a_result() -> None:
    body = json.dumps(
        {
            "response": {
                "response_status": "failure",
                "error_code": 1018,
                "error_message": "Order not found",
            }
        }
    ).encode()
    client, _ = make_client(answer(body))
    result = await client.status(ORDER)
    assert result.outcome is ChargeOutcome.NOT_FOUND
    assert result.response_code == "1018"


async def test_status_other_not_found_message_is_not_order_not_found() -> None:
    body = json.dumps(
        {"response_status": "failure", "error_code": 1016, "error_message": "Merchant not found"}
    ).encode()
    client, _ = make_client(answer(body))
    with pytest.raises(FlittRejected):
        await client.status(ORDER)


async def test_status_bad_signature_is_a_bad_answer() -> None:
    client, _ = make_client(answer(signed(approved(), secret="nope")))
    with pytest.raises(FlittBadAnswer):
        await client.status(ORDER)


# -- reverse -------------------------------------------------------------------


@pytest.mark.parametrize(
    ("reverse_status", "outcome"),
    [
        ("approved", ReverseOutcome.DONE),
        ("declined", ReverseOutcome.FAILED),
        ("created", ReverseOutcome.PENDING),
        ("processing", ReverseOutcome.PENDING),
        ("odd", ReverseOutcome.UNKNOWN),
        (None, ReverseOutcome.UNKNOWN),
    ],
)
async def test_reverse_status_mapping(reverse_status: str | None, outcome: ReverseOutcome) -> None:
    fields = {
        "order_id": ORDER,
        "reverse_id": "rf-1",
        "reverse_status": reverse_status,
        "reversal_amount": 500,
    }
    client, _ = make_client(answer(signed(fields)))
    result = await client.reverse(order_id=ORDER, amount=500, reverse_id="rf-1")
    assert result.outcome is outcome
    assert result.reversal_amount == 500


async def test_reverse_with_another_reverse_id_is_unknown() -> None:
    fields = {"order_id": ORDER, "reverse_id": "rf-2", "reverse_status": "approved"}
    client, _ = make_client(answer(signed(fields)))
    result = await client.reverse(order_id=ORDER, amount=500, reverse_id="rf-1")
    assert result.outcome is ReverseOutcome.UNKNOWN
    assert result.mismatch == "reverse_id"


async def test_reverse_error_code_is_rejected() -> None:
    body = json.dumps(
        {"response_status": "failure", "error_code": 1007, "error_message": "bad"}
    ).encode()
    client, _ = make_client(answer(body))
    with pytest.raises(FlittRejected):
        await client.reverse(order_id=ORDER, amount=500, reverse_id="rf-1")


# -- log lines -----------------------------------------------------------------


def all_log_text(logs: Sequence[MutableMapping[str, object]]) -> str:
    return json.dumps(logs, default=str)


@pytest.mark.parametrize(
    "handler",
    [
        answer(signed(approved())),
        answer(signed(approved(amount=1))),
        answer(json.dumps({"error_code": 1013, "error_message": f"dup {RECTOKEN}"}).encode()),
        answer(b"not json"),
        raising(httpx2.ReadTimeout("t")),
        raising(httpx2.ConnectError("c")),
    ],
)
async def test_one_log_line_per_call_without_secret_token_or_signature(handler: Handler) -> None:
    client, seen = make_client(handler)
    with capture_logs() as logs:
        try:
            await charge(client)
        except FlittUnknown, FlittRejected, FlittUnreachable:
            pass
    assert len(logs) == 1
    entry = logs[0]
    assert entry["event"] == "flitt_call"
    assert entry["order_id"] == ORDER
    assert entry["op"] == "recurring"
    assert isinstance(entry["duration_ms"], int)
    assert "outcome" in entry
    text = all_log_text(logs)
    assert SECRET not in text
    assert RECTOKEN not in text
    request_signature = str(sent(seen[0])["signature"])
    assert request_signature not in text
