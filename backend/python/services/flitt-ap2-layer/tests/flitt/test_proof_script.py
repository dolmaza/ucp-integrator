"""The T05 proof script, run in process against `httpx2.MockTransport` (no network).

Answers are shaped as the research note describes (docs/research/12-psp-sandbox-details.md).
The last test checks the real callbacks the live run saves (decision D4 row 16); it is skipped
until such a fixture exists.
"""

import importlib.util
import json
import sys
from collections.abc import Callable, Mapping
from pathlib import Path
from types import ModuleType

import httpx2
import pytest

from flitt_ap2_layer.flitt.signature import build_signature, verify_signature

SCRIPT = Path(__file__).resolve().parents[2] / "scripts" / "flitt_proof.py"
FIXTURES = Path(__file__).resolve().parents[1] / "fixtures" / "flitt"
SECRET = "proof-secret-5d2c9a"
TOKEN = "rt-SAVEDCARDTOKEN-0123456789abcdef0123456789-7c4e"
CARD = "4444555566661111"
CHECKOUT = "https://pay.flitt.com/merchants/abc/default/index.html?token=xyz"
HAND_WRITTEN = "# Proof\n\nHand-written text that must stay.\n"


def load_script() -> ModuleType:
    spec = importlib.util.spec_from_file_location("flitt_proof", SCRIPT)
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    sys.modules["flitt_proof"] = module
    spec.loader.exec_module(module)
    return module


proof = load_script()


def signed(fields: Mapping[str, object]) -> httpx2.Response:
    body = {**fields, "signature": build_signature(fields, SECRET)}
    return httpx2.Response(200, json={"response": body})


def failure(code: int, message: str) -> httpx2.Response:
    return httpx2.Response(
        200,
        json={
            "response": {
                "response_status": "failure",
                "error_code": code,
                "error_message": message,
                "request_id": "req-1",
            }
        },
    )


class FakeFlitt:
    """Flitt as the research note describes it, enough for every step of the proof."""

    def __init__(self) -> None:
        self.orders: dict[str, int] = {}
        self.reversed: dict[str, int] = {}
        self.reverses: dict[str, httpx2.Response] = {}
        self.save_order: str | None = None
        self.status_reads = 0

    def __call__(self, request: httpx2.Request) -> httpx2.Response:
        req = json.loads(request.content)["request"]
        assert verify_signature(req, SECRET)
        order_id = str(req["order_id"])
        path = request.url.path
        if path == "/api/checkout/url":
            self.save_order = order_id
            return httpx2.Response(
                200,
                json={
                    "response": {
                        "response_status": "success",
                        "checkout_url": CHECKOUT,
                        "payment_id": 111,
                    }
                },
            )
        if path == "/api/recurring":
            if order_id in self.orders:
                return failure(1013, f"Duplicate order {order_id} for merchant 1549901")
            self.orders[order_id] = int(req["amount"])
            return signed(self.order_fields(order_id) | {"rectoken": TOKEN})
        if path == "/api/status/order_id":
            if order_id == self.save_order:
                self.status_reads += 1
                if self.status_reads == 1:
                    return signed({"order_id": order_id, "order_status": "created", "amount": 100})
                return signed(
                    {
                        "order_id": order_id,
                        "order_status": "approved",
                        "response_status": "success",
                        "amount": 100,
                        "currency": "GEL",
                        "rectoken": TOKEN,
                        "rectoken_lifetime": "01.12.2028 00:00:00",
                        "masked_card": "444455XXXXXX1111",
                        "sender_account": CARD,
                    }
                )
            if order_id not in self.orders:
                return failure(1018, f"Order not found ({order_id})")
            return signed(self.order_fields(order_id))
        if path == "/api/reverse/order_id":
            reverse_id = str(req["reverse_id"])
            if reverse_id not in self.reverses:
                self.reversed[order_id] = self.reversed.get(order_id, 0) + int(req["amount"])
                self.reverses[reverse_id] = signed(
                    {
                        "order_id": order_id,
                        "reverse_id": reverse_id,
                        "reverse_status": "approved",
                        "response_status": "success",
                        "reversal_amount": req["amount"],
                        "transaction_id": 555,
                    }
                )
            return self.reverses[reverse_id]
        return httpx2.Response(404)

    def order_fields(self, order_id: str) -> dict[str, object]:
        amount = self.orders[order_id]
        reversed_amount = self.reversed.get(order_id, 0)
        return {
            "order_id": order_id,
            "order_status": "reversed" if reversed_amount >= amount else "approved",
            "response_status": "success",
            "amount": amount,
            "actual_amount": amount - reversed_amount,
            "reversal_amount": reversed_amount,
            "currency": "GEL",
            "payment_id": 222,
            "masked_card": "444455XXXXXX1111",
        }


@pytest.fixture
def env(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setenv("FLITT_SECRET_KEY", SECRET)
    monkeypatch.setenv("FLITT_BASE_URL", "https://pay.flitt.test")
    monkeypatch.delenv("FLITT_CALLBACK_BASE_URL", raising=False)


@pytest.fixture
def run(tmp_path: Path, env: None) -> Callable[..., int]:
    fake = FakeFlitt()
    docs = tmp_path / "flitt-proof.md"
    docs.write_text(
        HAND_WRITTEN + "\n" + proof.RESULTS_START + "\nold\n" + proof.RESULTS_END + "\nAfter.\n"
    )

    def go(*argv: str) -> int:
        return proof.main(
            list(argv),
            transport=httpx2.MockTransport(fake),
            data_dir=tmp_path / "data",
            fixtures_dir=tmp_path / "fixtures",
            docs_path=docs,
        )

    return go


LABELS = (
    "save",
    "wait",
    "charge",
    "status-after-charge",
    "refund",
    "status-after-refund",
    "charge-2",
    "partial-refund",
    "status-after-partial-refund",
    "unknown-order",
    "duplicate-order",
    "duplicate-reverse",
    "status-after-duplicate-reverse",
)


def test_help_works(capsys: pytest.CaptureFixture[str]) -> None:
    with pytest.raises(SystemExit) as exit_info:
        proof.main(["--help"])
    assert exit_info.value.code == 0
    out = capsys.readouterr().out
    assert "cloudflared tunnel --url http://localhost:8765" in out
    assert "published public test values" in out


def test_full_run_writes_state_fixtures_and_results(
    run: Callable[..., int], tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    assert run("save") == 0
    assert CHECKOUT in capsys.readouterr().out
    assert run("wait", "--interval", "0") == 0
    assert run("all") == 0
    out = capsys.readouterr().out

    state = json.loads((tmp_path / "data" / "state.json").read_text())
    assert state["card"]["rectoken"] == TOKEN
    assert {r["step"] for r in state["results"]} == set(LABELS)

    fixtures = tmp_path / "fixtures"
    for label in LABELS:
        assert (fixtures / f"{label}.request.json").is_file(), label
        assert (fixtures / f"{label}.response.json").is_file(), label

    charge_request = json.loads((fixtures / "charge.request.json").read_text())
    assert charge_request["body"]["request"]["rectoken"] == "****" + TOKEN[-4:]
    assert len(charge_request["body"]["request"]["signature"]) == 40  # left as on the wire
    wait_answer = json.loads((fixtures / "wait.response.json").read_text())
    assert wait_answer["signature_verifies"] is True  # checked before masking
    assert wait_answer["body"]["response"]["rectoken"] == "****" + TOKEN[-4:]
    assert wait_answer["body"]["response"]["sender_account"] == "****" + CARD[-4:]
    duplicate = json.loads((fixtures / "duplicate-order.response.json").read_text())
    assert duplicate["body"]["response"]["error_code"] == 1013

    docs = (tmp_path / "flitt-proof.md").read_text()
    assert docs.startswith(HAND_WRITTEN)
    assert docs.endswith("After.\n")
    assert "\nold\n" not in docs
    table = docs.split(proof.RESULTS_START)[1].split(proof.RESULTS_END)[0]
    assert "| unknown-order | 200 |" in table
    assert "not_found" in table
    assert "FlittRejected 1013" in table
    assert "| duplicate-reverse | 200 |" in table

    assert "****" + TOKEN[-4:] in out
    written = [out, docs] + [p.read_text() for p in fixtures.iterdir()]
    for text in written:
        assert TOKEN not in text
        assert TOKEN[:-4] not in text
        assert SECRET not in text
        assert CARD not in text


def test_charge_without_saved_card_fails_cleanly(
    run: Callable[..., int], capsys: pytest.CaptureFixture[str]
) -> None:
    assert run("charge") == 1
    assert "no saved-card token yet" in capsys.readouterr().err


def test_sign_prints_our_signature(env: None, capsys: pytest.CaptureFixture[str]) -> None:
    assert proof.main(["sign", "order_id=A", "amount=0"]) == 0
    out = capsys.readouterr().out
    assert build_signature({"order_id": "A", "amount": "0"}, SECRET) in out
    assert SECRET not in out


@pytest.mark.anyio
async def test_callback_receiver_saves_bytes_and_checks_signature(tmp_path: Path) -> None:
    lines: list[str] = []
    app = proof.callback_app(tmp_path, SECRET, lines.append)
    fields = {"order_id": "gaia26-save-1", "order_status": "approved", "rectoken": TOKEN}
    good = json.dumps({**fields, "signature": build_signature(fields, SECRET)}).encode()
    bad = json.dumps({**fields, "signature": "0" * 40}).encode()
    async with httpx2.AsyncClient(
        transport=httpx2.ASGITransport(app=app), base_url="http://receiver"
    ) as http:
        assert (await http.post("/flitt/callback", content=good)).status_code == 200
        assert (await http.post("/flitt/callback", content=bad)).status_code == 200
        form = "order_id=gaia26-save-1&order_status=approved&signature=abc"
        assert (await http.post("/card/return", content=form)).status_code == 200
    assert (tmp_path / "callback-001-server.json").read_bytes() == good
    assert (tmp_path / "callback-003-return.txt").read_text() == form
    assert "signature verifies: yes" in lines[0]
    assert "signature verifies: NO" in lines[1]
    assert all(TOKEN not in line and SECRET not in line for line in lines)


REAL_CALLBACKS = sorted(FIXTURES.glob("callback-*-server.json"))


@pytest.mark.parametrize("path", REAL_CALLBACKS, ids=[p.name for p in REAL_CALLBACKS])
def test_real_callback_signature_verifies(path: Path) -> None:
    """Decision D4 row 16: a real callback saved by the live run verifies with T04's code."""
    fields = json.loads(path.read_bytes())
    fields = fields.get("response", fields)
    assert verify_signature(fields, proof.DEFAULT_SECRET)


def test_token_first_seen_in_an_answer_is_masked_everywhere_in_it() -> None:
    token = "abcdef0123456789abcdef0123456789quch"
    answer = {
        "response": {
            "rectoken": token,
            "response_signature_string": f"**********|100|GEL|{token}|approved",
        }
    }
    masked = proof.mask_json(answer, [])
    assert token not in str(masked)
    assert masked == {
        "response": {
            "rectoken": "****quch",
            "response_signature_string": "**********|100|GEL|****quch|approved",
        }
    }
