"""Flitt sandbox proof (task T05): save a card, charge it, read status, refund, and save answers.

A person runs it step by step against Flitt's public test merchant, because the card save needs
3-D Secure in a browser. Every request and answer is saved under `tests/fixtures/flitt/`, every
call is timed, and the results table in `docs/flitt-proof.md` is rewritten between its markers.
Run `--help` for the steps. Nothing here prints the secret, a card number or the saved-card token.
"""

import argparse
import asyncio
import json
import os
import re
import sys
import time
import uuid
from collections.abc import Awaitable, Callable, Mapping, MutableMapping, Sequence
from dataclasses import dataclass, field
from datetime import UTC, datetime
from pathlib import Path
from typing import Any, Self
from urllib.parse import parse_qsl

import httpx2

from flitt_ap2_layer.flitt import (
    FlittClient,
    FlittError,
    FlittRejected,
    OrderResult,
    ReverseResult,
    new_pay_order_id,
    new_save_order_id,
    verify_signature,
)
from flitt_ap2_layer.flitt.models import SAVE_AMOUNT, unwrap_answer

SVC_DIR = Path(__file__).resolve().parents[1]
DEFAULT_DATA_DIR = SVC_DIR / "data" / "flitt-proof"  # git-ignored (`data/` in .gitignore)
DEFAULT_FIXTURES_DIR = SVC_DIR / "tests" / "fixtures" / "flitt"
DEFAULT_DOCS_PATH = SVC_DIR / "docs" / "flitt-proof.md"

# Flitt's published public test values (docs.flitt.com/api/testing).
DEFAULT_BASE_URL = "https://pay.flitt.com"
DEFAULT_MERCHANT_ID = "1549901"
DEFAULT_SECRET = "test"  # noqa: S105 - Flitt's published public test secret, not a real one
DEFAULT_RECEIVER_PORT = 8765
DEFAULT_PUBLIC_BASE_URL = f"http://localhost:{DEFAULT_RECEIVER_PORT}"

RESULTS_START = "<!-- flitt-proof-results:start -->"
RESULTS_END = "<!-- flitt-proof-results:end -->"
FINAL_ORDER_STATUSES = frozenset({"approved", "declined", "expired", "reversed"})
MAX_CALLBACK_BYTES = 64 * 1024  # decision D3 row 25

EPILOG = f"""\
environment (defaults are Flitt's published public test values, not secrets):
  FLITT_BASE_URL           default {DEFAULT_BASE_URL}
  FLITT_MERCHANT_ID        default {DEFAULT_MERCHANT_ID} (public test merchant)
  FLITT_SECRET_KEY         default the public test secret (never printed)
  FLITT_CALLBACK_BASE_URL  default empty: no server_callback_url is sent (decision D3 row 45)
  PUBLIC_BASE_URL          default {DEFAULT_PUBLIC_BASE_URL}: response_url is <this>/card/return

order of a live run (from backend/python):
  1. callbacks --port {DEFAULT_RECEIVER_PORT}   (own terminal; leave it running)
  2. cloudflared tunnel --url http://localhost:{DEFAULT_RECEIVER_PORT}   (own terminal), then
     export FLITT_CALLBACK_BASE_URL=https://<name>.trycloudflare.com
  3. save   -> open the printed checkout URL, pay with the 3-D Secure test card
  4. wait   -> polls until the save order is final and keeps the saved-card token
  5. all    -> charge, status, refund, status, partial-refund, unknown-order,
               duplicate-order, duplicate-reverse

state: <data dir>/state.json (git-ignored). fixtures: tests/fixtures/flitt/.
"""


class ProofError(Exception):
    """A step cannot run (missing state, bad argument). The message is safe to print."""


# ---------------------------------------------------------------------------
# Masking
# ---------------------------------------------------------------------------

_DIGITS = re.compile(r"\d{13,19}")


def last4(value: str) -> str:
    """The value masked to its last 4 characters."""
    return "****" + value[-4:] if len(value) > 4 else "****"


def _luhn_ok(number: str) -> bool:
    total = 0
    for i, ch in enumerate(reversed(number)):
        d = int(ch)
        if i % 2 == 1:
            d = d * 2 - 9 if d > 4 else d * 2
        total += d
    return total % 10 == 0


def mask_text(text: str, hidden: Sequence[str]) -> str:
    """Replace each hidden value and every card-number-like digit run by its last 4."""
    for value in hidden:
        if value:
            text = text.replace(value, last4(value))
    return _DIGITS.sub(lambda m: last4(m.group()) if _luhn_ok(m.group()) else m.group(), text)


def _rectokens(value: object) -> list[str]:
    """Every `rectoken` value found anywhere in a JSON value."""
    if isinstance(value, dict):
        found = [v for k, v in value.items() if k == "rectoken" and isinstance(v, str) and v]
        return found + [t for item in value.values() for t in _rectokens(item)]
    if isinstance(value, list):
        return [t for item in value for t in _rectokens(item)]
    return []


def mask_json(value: object, hidden: Sequence[str]) -> object:
    """A copy of a JSON value with `rectoken`, card numbers and hidden values masked.

    A token first seen in this very value is hidden everywhere in it, for example inside
    the `response_signature_string` that the test merchant sends back.
    """
    hidden = [*hidden, *_rectokens(value)]
    return _mask_json(value, hidden)


def _mask_json(value: object, hidden: Sequence[str]) -> object:
    if isinstance(value, dict):
        out: dict[str, object] = {}
        for key, item in value.items():
            if key == "rectoken" and isinstance(item, str) and item:
                out[key] = last4(item)
            else:
                out[key] = _mask_json(item, hidden)
        return out
    if isinstance(value, list):
        return [_mask_json(item, hidden) for item in value]
    if isinstance(value, str):
        return mask_text(value, hidden)
    return value


# ---------------------------------------------------------------------------
# Recording every request and answer (the client does not hand back raw bytes)
# ---------------------------------------------------------------------------


@dataclass
class Exchange:
    method: str
    url: str
    request_body: bytes
    started: float
    http_status: int | None = None
    response_body: bytes | None = None
    duration_ms: int | None = None


@dataclass
class Recorder:
    """`httpx2` event hooks that keep every request and answer of the proof's client."""

    exchanges: list[Exchange] = field(default_factory=list)

    async def on_request(self, request: httpx2.Request) -> None:
        exchange = Exchange(
            method=request.method,
            url=str(request.url),
            request_body=request.content,
            started=time.perf_counter(),
        )
        request.extensions["flitt_proof_exchange"] = len(self.exchanges)
        self.exchanges.append(exchange)

    async def on_response(self, response: httpx2.Response) -> None:
        await response.aread()
        index = response.request.extensions.get("flitt_proof_exchange")
        if not isinstance(index, int):
            return
        exchange = self.exchanges[index]
        exchange.http_status = response.status_code
        exchange.response_body = response.content
        exchange.duration_ms = round((time.perf_counter() - exchange.started) * 1000)


# ---------------------------------------------------------------------------
# Context and state
# ---------------------------------------------------------------------------


@dataclass
class Config:
    base_url: str
    merchant_id: int
    secret: str
    callback_base_url: str
    public_base_url: str

    @classmethod
    def from_env(cls, env: Mapping[str, str]) -> Self:
        merchant = env.get("FLITT_MERCHANT_ID", "") or DEFAULT_MERCHANT_ID
        if not merchant.isdigit():
            raise ProofError("FLITT_MERCHANT_ID must be a number")
        return cls(
            base_url=env.get("FLITT_BASE_URL", "") or DEFAULT_BASE_URL,
            merchant_id=int(merchant),
            secret=env.get("FLITT_SECRET_KEY", "") or DEFAULT_SECRET,
            callback_base_url=env.get("FLITT_CALLBACK_BASE_URL", ""),
            public_base_url=env.get("PUBLIC_BASE_URL", "") or DEFAULT_PUBLIC_BASE_URL,
        )


@dataclass
class Proof:
    client: FlittClient
    recorder: Recorder
    config: Config
    state: dict[str, Any]
    state_path: Path
    fixtures_dir: Path

    def token(self) -> str:
        card = self.state.get("card") or {}
        token = card.get("rectoken")
        if not isinstance(token, str) or not token:
            raise ProofError("no saved-card token yet: run `save`, pay in the browser, `wait`")
        return token

    def hidden(self) -> list[str]:
        card = self.state.get("card") or {}
        token = card.get("rectoken")
        return [self.config.secret, token] if isinstance(token, str) else [self.config.secret]

    def save_state(self) -> None:
        self.state_path.parent.mkdir(parents=True, exist_ok=True)
        self.state_path.write_text(json.dumps(self.state, indent=2) + "\n")
        self.state_path.chmod(0o600)

    def need(self, key: str, hint: str) -> dict[str, Any]:
        value = self.state.get(key)
        if not isinstance(value, dict):
            raise ProofError(f"no {key} in the state file yet: run `{hint}` first")
        return value


def load_state(path: Path) -> dict[str, Any]:
    if not path.exists():
        return {"results": []}
    data = json.loads(path.read_text())
    if not isinstance(data, dict):
        return {"results": []}
    data.setdefault("results", [])
    return data


# ---------------------------------------------------------------------------
# One recorded call
# ---------------------------------------------------------------------------


def _answer_fields(body: bytes | None) -> dict[str, object]:
    if body is None:
        return {}
    try:
        return unwrap_answer(body)
    except FlittError:
        return {}


def _write_json(path: Path, data: object) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False) + "\n")


def _body_json(body: bytes, hidden: Sequence[str]) -> dict[str, object]:
    try:
        return {"body": mask_json(json.loads(body), hidden)}
    except ValueError:
        return {"body_text": mask_text(body.decode("utf-8", "replace"), hidden)}


def _write_fixtures(proof: Proof, label: str, exchange: Exchange) -> None:
    hidden = proof.hidden()
    _write_json(
        proof.fixtures_dir / f"{label}.request.json",
        {
            "method": exchange.method,
            "url": exchange.url,
            **_body_json(exchange.request_body, hidden),
        },
    )
    response: dict[str, object] = {
        "http_status": exchange.http_status,
        "duration_ms": exchange.duration_ms,
    }
    if exchange.response_body is not None:
        fields = _answer_fields(exchange.response_body)
        # Checked on the raw answer, before masking: does our recipe verify Flitt's signature?
        response["signature_verifies"] = (
            verify_signature(fields, proof.config.secret) if "signature" in fields else None
        )
        response.update(_body_json(exchange.response_body, hidden))
    else:
        response["error"] = "no answer"
    _write_json(proof.fixtures_dir / f"{label}.response.json", response)


def _reading(result: object) -> str:
    if isinstance(result, OrderResult | ReverseResult):
        text = result.outcome.value
        return f"{text} (mismatch {result.mismatch})" if result.mismatch else text
    if isinstance(result, FlittRejected):
        return f"FlittRejected {result.code}"
    if isinstance(result, FlittError):
        return type(result).__name__
    return "created" if result is not None else ""


def _status_fields(fields: Mapping[str, object], hidden: Sequence[str]) -> str:
    parts = []
    for name in (
        "response_status",
        "order_status",
        "reverse_status",
        "actual_amount",
        "reversal_amount",
        "error_code",
    ):
        if fields.get(name) not in (None, ""):
            parts.append(f"{name}={fields[name]}")
    message = fields.get("error_message")
    if isinstance(message, str) and message:
        parts.append(f"error_message={mask_text(message, hidden)[:80]}")
    return ", ".join(parts).replace("|", "/")


async def call[R](proof: Proof, label: str, fn: Callable[[], Awaitable[R]]) -> R | FlittError:
    """Run one Flitt call: time it, save its fixtures, print it, add it to the results."""
    first = len(proof.recorder.exchanges)
    started = time.perf_counter()
    outcome: R | FlittError
    try:
        outcome = await fn()
    except FlittError as exc:
        outcome = exc
    duration_ms = round((time.perf_counter() - started) * 1000)
    new = proof.recorder.exchanges[first:]
    exchange = new[-1] if new else None
    if exchange is not None:
        _write_fixtures(proof, label, exchange)
    fields = _answer_fields(exchange.response_body if exchange else None)
    hidden = proof.hidden()
    row = {
        "step": label,
        "http_status": exchange.http_status if exchange else None,
        "flitt": _status_fields(fields, hidden),
        "reading": _reading(outcome),
        "duration_ms": duration_ms,
        "at": datetime.now(UTC).strftime("%Y-%m-%d %H:%M:%S"),
    }
    results = [r for r in proof.state["results"] if r.get("step") != label]
    results.append(row)
    proof.state["results"] = results
    proof.save_state()
    print(
        f"[{label}] HTTP {row['http_status']} {duration_ms} ms  {row['flitt'] or '-'}"
        f"  -> {row['reading']}"
    )
    if isinstance(outcome, FlittError):
        print(f"[{label}] error: {mask_text(str(outcome), hidden)}")
    return outcome


# ---------------------------------------------------------------------------
# Steps
# ---------------------------------------------------------------------------


def _reverse_id() -> str:
    return f"gaia26-rev-{uuid.uuid4().hex}"  # 43 characters, under Flitt's 50


async def step_save(proof: Proof, args: argparse.Namespace) -> None:
    order_id = new_save_order_id()
    proof.state = {"results": proof.state["results"], "save": {"order_id": order_id}}
    proof.save_state()
    result = await call(proof, "save", lambda: proof.client.create_save_order(order_id))
    if isinstance(result, FlittError) or result.checkout_url is None:
        raise ProofError("Flitt did not give a checkout URL; see the error above")
    proof.state["save"]["checkout_url"] = result.checkout_url
    proof.save_state()
    print(f"save order: {order_id}")
    print("open this page in the browser and pay with the 3-D Secure test card:")
    print(result.checkout_url)
    print("then run: wait")


async def step_wait(proof: Proof, args: argparse.Namespace) -> None:
    order_id = proof.need("save", "save")["order_id"]
    deadline = time.monotonic() + args.timeout
    while True:
        result = await call(
            proof, "wait", lambda: proof.client.status(order_id, expected_amount=SAVE_AMOUNT)
        )
        if isinstance(result, OrderResult):
            if result.card is not None:
                proof.state["card"] = {
                    "rectoken": result.card.rectoken,
                    "masked_card": result.card.masked_card,
                    "rectoken_lifetime": result.card.rectoken_lifetime,
                }
                proof.save_state()
            if result.order_status in FINAL_ORDER_STATUSES:
                break
        if time.monotonic() >= deadline:
            raise ProofError(f"the save order is not final after {args.timeout} s")
        await asyncio.sleep(args.interval)
    card = proof.state.get("card")
    if card is None:
        print(
            f"order is {result.order_status}, but Flitt gave NO saved-card token. "
            "Try `save` again with card 4444555511116666 (no 3-D Secure)."
        )
        return
    print(
        f"order is {result.order_status}; card {card['masked_card']}, "
        f"token {last4(card['rectoken'])}, token lifetime {card['rectoken_lifetime']}"
    )


async def _charge(proof: Proof, key: str, label: str, amount: int) -> None:
    token = proof.token()
    order_id = new_pay_order_id()
    proof.state[key] = {"order_id": order_id, "amount": amount}
    proof.state["current"] = {"order_id": order_id, "label": label}
    proof.save_state()
    await call(
        proof,
        label,
        lambda: proof.client.recurring(order_id=order_id, amount=amount, rectoken=token),
    )


async def _status(proof: Proof, label: str | None = None) -> None:
    current = proof.need("current", "charge")
    label = label or f"status-after-{current['label']}"
    await call(proof, label, lambda: proof.client.status(current["order_id"]))


async def _reverse(
    proof: Proof, key: str, label: str, order: Mapping[str, Any], amount: int
) -> None:
    reverse_id = _reverse_id()
    proof.state[key] = {"order_id": order["order_id"], "reverse_id": reverse_id, "amount": amount}
    proof.state["current"] = {"order_id": order["order_id"], "label": label}
    proof.save_state()
    await call(
        proof,
        label,
        lambda: proof.client.reverse(
            order_id=order["order_id"], amount=amount, reverse_id=reverse_id
        ),
    )


async def step_charge(proof: Proof, args: argparse.Namespace) -> None:
    await _charge(proof, "charge", "charge", args.amount)


async def step_status(proof: Proof, args: argparse.Namespace) -> None:
    await _status(proof)


async def step_refund(proof: Proof, args: argparse.Namespace) -> None:
    charge = proof.need("charge", "charge")
    await _reverse(proof, "refund", "refund", charge, int(charge["amount"]))


async def step_partial_refund(proof: Proof, args: argparse.Namespace) -> None:
    if not 0 < args.refund_amount < args.second_amount:
        raise ProofError("the partial refund must be above 0 and below the second charge")
    await _charge(proof, "charge2", "charge-2", args.second_amount)
    charge2 = proof.need("charge2", "partial-refund")
    await _reverse(proof, "partial_refund", "partial-refund", charge2, args.refund_amount)
    await _status(proof)


async def step_unknown_order(proof: Proof, args: argparse.Namespace) -> None:
    never_sent = new_pay_order_id()
    await call(proof, "unknown-order", lambda: proof.client.status(never_sent))


async def step_duplicate_order(proof: Proof, args: argparse.Namespace) -> None:
    charge = proof.need("charge", "charge")
    token = proof.token()
    await call(
        proof,
        "duplicate-order",
        lambda: proof.client.recurring(
            order_id=charge["order_id"], amount=int(charge["amount"]), rectoken=token
        ),
    )


async def step_duplicate_reverse(proof: Proof, args: argparse.Namespace) -> None:
    # The partial reversal leaves money on the order, so a repeat could really reverse again:
    # this shows whether Flitt treats the used `reverse_id` as a repeat.
    used = proof.need("partial_refund", "partial-refund")
    await call(
        proof,
        "duplicate-reverse",
        lambda: proof.client.reverse(
            order_id=used["order_id"], amount=int(used["amount"]), reverse_id=used["reverse_id"]
        ),
    )
    proof.state["current"] = {"order_id": used["order_id"], "label": "duplicate-reverse"}
    proof.save_state()
    await _status(proof)


ALL_STEPS: tuple[tuple[str, Callable[[Proof, argparse.Namespace], Awaitable[None]]], ...] = (
    ("charge", step_charge),
    ("status", step_status),
    ("refund", step_refund),
    ("status", step_status),
    ("partial-refund", step_partial_refund),
    ("unknown-order", step_unknown_order),
    ("duplicate-order", step_duplicate_order),
    ("duplicate-reverse", step_duplicate_reverse),
)


async def step_all(proof: Proof, args: argparse.Namespace) -> None:
    failed: list[str] = []
    for name, step in ALL_STEPS:
        print(f"--- {name}")
        try:
            await step(proof, args)
        except ProofError as exc:
            print(f"[{name}] skipped: {exc}")
            failed.append(name)
    if failed:
        raise ProofError(f"steps that could not run: {', '.join(failed)}")


STEPS: dict[str, Callable[[Proof, argparse.Namespace], Awaitable[None]]] = {
    "save": step_save,
    "wait": step_wait,
    "charge": step_charge,
    "status": step_status,
    "refund": step_refund,
    "partial-refund": step_partial_refund,
    "unknown-order": step_unknown_order,
    "duplicate-order": step_duplicate_order,
    "duplicate-reverse": step_duplicate_reverse,
    "all": step_all,
}


# ---------------------------------------------------------------------------
# Results table in docs/flitt-proof.md
# ---------------------------------------------------------------------------


def results_table(results: Sequence[Mapping[str, Any]]) -> str:
    lines = [
        "| Step | HTTP | Flitt status fields | Our reading | Duration (ms) | At (UTC) |",
        "|---|---|---|---|---|---|",
    ]
    for r in results:
        lines.append(
            f"| {r['step']} | {r['http_status'] if r['http_status'] is not None else '-'} "
            f"| {r['flitt'] or '-'} | {r['reading'] or '-'} | {r['duration_ms']} | {r['at']} |"
        )
    return "\n".join(lines)


def write_results(docs_path: Path, results: Sequence[Mapping[str, Any]]) -> None:
    """Rewrite only the part of the file between the two marker lines."""
    block = f"{RESULTS_START}\n{results_table(results)}\n{RESULTS_END}"
    text = docs_path.read_text() if docs_path.exists() else ""
    start, end = text.find(RESULTS_START), text.find(RESULTS_END)
    if start != -1 and end > start:
        text = text[:start] + block + text[end + len(RESULTS_END) :]
    else:
        text = (text.rstrip("\n") + "\n\n" if text else "") + block + "\n"
    docs_path.parent.mkdir(parents=True, exist_ok=True)
    docs_path.write_text(text)


# ---------------------------------------------------------------------------
# Callback receiver
# ---------------------------------------------------------------------------

Scope = MutableMapping[str, Any]
Message = MutableMapping[str, Any]
Receive = Callable[[], Awaitable[Message]]
Send = Callable[[Message], Awaitable[None]]


def _callback_fields(body: bytes) -> dict[str, object] | None:
    try:
        data = json.loads(body)
    except ValueError:
        try:
            return dict(
                parse_qsl(body.decode("utf-8"), keep_blank_values=True, strict_parsing=True)
            )
        except ValueError:
            return None
    if isinstance(data, dict) and isinstance(data.get("response"), dict):
        data = data["response"]
    return {str(k): v for k, v in data.items()} if isinstance(data, dict) else None


def callback_app(
    fixtures_dir: Path, secret: str, out: Callable[[str], None] = print
) -> Callable[[Scope, Receive, Send], Awaitable[None]]:
    """A tiny ASGI app: every POST body is saved byte for byte and its signature checked.

    The bodies are kept as they arrived, `rectoken` included, because the signature test needs
    the exact bytes; the fixture README says the token belongs to the public test merchant.
    """

    async def reply(send: Send, status: int, text: str) -> None:
        await send(
            {
                "type": "http.response.start",
                "status": status,
                "headers": [(b"content-type", b"text/plain; charset=utf-8")],
            }
        )
        await send({"type": "http.response.body", "body": text.encode()})

    async def app(scope: Scope, receive: Receive, send: Send) -> None:
        if scope["type"] != "http":
            return
        path = str(scope.get("path", ""))
        if scope.get("method") != "POST":
            await reply(send, 200, "Flitt proof receiver is running. Go back to the terminal.\n")
            return
        body = b""
        while True:
            message = await receive()
            body += message.get("body", b"")
            if len(body) > MAX_CALLBACK_BYTES:
                out(f"callback on {path}: body over 64 KiB, not saved")
                await reply(send, 413, "too large\n")
                return
            if not message.get("more_body", False):
                break
        kind = "server" if path.endswith("/flitt/callback") else "return"
        if not path.endswith(("/flitt/callback", "/card/return")):
            kind = "other"
        fields = _callback_fields(body)
        is_json = body.lstrip().startswith(b"{")
        fixtures_dir.mkdir(parents=True, exist_ok=True)
        seq = len(list(fixtures_dir.glob("callback-*"))) + 1
        name = f"callback-{seq:03d}-{kind}.{'json' if is_json else 'txt'}"
        (fixtures_dir / name).write_bytes(body)
        if fields is None:
            out(f"callback {name} on {path}: body not readable, signature not checked")
        else:
            verdict = "yes" if verify_signature(fields, secret) else "NO"
            hidden = [secret] + [v for v in (fields.get("rectoken"),) if isinstance(v, str)]
            order = mask_text(str(fields.get("order_id", "-")), hidden)
            status = mask_text(str(fields.get("order_status", "-")), hidden)
            out(
                f"callback {name} on {path}: order_id={order} order_status={status} "
                f"signature verifies: {verdict}"
            )
        await reply(send, 200, "OK\n")

    return app


def run_callbacks(port: int, fixtures_dir: Path, secret: str) -> None:
    import uvicorn

    print(f"receiver on http://localhost:{port}; callback bodies go to {fixtures_dir}")
    print(f"tunnel (own terminal): cloudflared tunnel --url http://localhost:{port}")
    uvicorn.run(callback_app(fixtures_dir, secret), host="127.0.0.1", port=port, lifespan="off")


# ---------------------------------------------------------------------------
# Signature example and entry point
# ---------------------------------------------------------------------------


def run_sign(pairs: Sequence[str], secret: str) -> None:
    params: dict[str, object] = {}
    for pair in pairs:
        name, sep, value = pair.partition("=")
        if not sep or not name:
            raise ProofError(f"expected name=value, got {pair!r}")
        params[name] = value
    from flitt_ap2_layer.flitt import build_signature

    print(f"signature: {build_signature(params, secret)}")


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="flitt_proof.py",
        description="Flitt sandbox proof against the public test merchant (task T05).",
        epilog=EPILOG,
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )
    sub = parser.add_subparsers(dest="step", required=True, metavar="step")
    sub.add_parser("save", help="create the card-save order and print the checkout URL")
    wait = sub.add_parser("wait", help="poll the save order until final; keep the token")
    wait.add_argument("--interval", type=float, default=3.0, help="seconds between reads")
    wait.add_argument("--timeout", type=float, default=900.0, help="give up after seconds")
    charge = sub.add_parser("charge", help="charge the saved card with a fresh order id")
    charge.add_argument("--amount", type=int, default=100, help="minor units (100 = 1.00 GEL)")
    sub.add_parser("status", help="read the status of the last order")
    sub.add_parser("refund", help="fully reverse the `charge` order")
    partial = sub.add_parser("partial-refund", help="second charge, partial reversal, status")
    partial.add_argument(
        "--amount", dest="second_amount", type=int, default=200, help="second charge, minor units"
    )
    partial.add_argument("--refund-amount", type=int, default=100, help="minor units")
    sub.add_parser("unknown-order", help="status read of an order id that was never sent")
    sub.add_parser("duplicate-order", help="charge again with the used `charge` order id")
    sub.add_parser("duplicate-reverse", help="repeat the partial reversal with its reverse_id")
    every = sub.add_parser("all", help="every step after save and wait, in order")
    every.add_argument("--amount", type=int, default=100, help="first charge, minor units")
    every.add_argument("--second-amount", type=int, default=200, help="second charge")
    every.add_argument("--refund-amount", type=int, default=100, help="partial reversal")
    cb = sub.add_parser("callbacks", help="run the local callback receiver")
    cb.add_argument("--port", type=int, default=DEFAULT_RECEIVER_PORT)
    sign = sub.add_parser("sign", help="print our signature of name=value pairs")
    sign.add_argument("pairs", nargs="+", metavar="name=value")
    return parser


def main(
    argv: Sequence[str] | None = None,
    *,
    transport: httpx2.AsyncBaseTransport | None = None,
    data_dir: Path | None = None,
    fixtures_dir: Path | None = None,
    docs_path: Path | None = None,
) -> int:
    args = build_parser().parse_args(argv)
    fixtures = fixtures_dir or DEFAULT_FIXTURES_DIR
    try:
        config = Config.from_env(os.environ)
        if args.step == "callbacks":
            run_callbacks(args.port, fixtures, config.secret)
            return 0
        if args.step == "sign":
            run_sign(args.pairs, config.secret)
            return 0
        return asyncio.run(
            _run_step(args, config, transport, data_dir or DEFAULT_DATA_DIR, fixtures, docs_path)
        )
    except ProofError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1


async def _run_step(
    args: argparse.Namespace,
    config: Config,
    transport: httpx2.AsyncBaseTransport | None,
    data_dir: Path,
    fixtures_dir: Path,
    docs_path: Path | None,
) -> int:
    recorder = Recorder()
    state_path = data_dir / "state.json"
    async with httpx2.AsyncClient(
        transport=transport,
        event_hooks={"request": [recorder.on_request], "response": [recorder.on_response]},
    ) as http:
        proof = Proof(
            client=FlittClient(
                http=http,
                base_url=config.base_url,
                merchant_id=config.merchant_id,
                secret_key=config.secret,
                public_base_url=config.public_base_url,
                callback_base_url=config.callback_base_url,
            ),
            recorder=recorder,
            config=config,
            state=load_state(state_path),
            state_path=state_path,
            fixtures_dir=fixtures_dir,
        )
        code = 0
        try:
            await STEPS[args.step](proof, args)
        except ProofError as exc:
            print(f"error: {exc}", file=sys.stderr)
            code = 1
        write_results(docs_path or DEFAULT_DOCS_PATH, proof.state["results"])
        return code


if __name__ == "__main__":
    sys.exit(main())
