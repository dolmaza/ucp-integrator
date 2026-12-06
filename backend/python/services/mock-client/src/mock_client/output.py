"""Numbered step lines, the failure every step may raise, and the display words [P2, P3, P11]."""

import time
from collections.abc import Generator
from contextlib import contextmanager
from dataclasses import dataclass
from typing import Any, Self, TextIO

import httpx2

# The one status vocabulary [P3]; the same words as the layer's `web/status.py` (a test
# marked `integration`, T17b/T26, compares them). Copied, because the mock client never
# imports the layer.
PAID = "Paid"
ALLOWED_NOT_PAID = "Allowed, not yet paid"
WAITING_APPROVAL = "Waiting for your approval"
APPROVED_NOT_PAID = "Approved, not yet paid"
REFUSED_BY_YOU = "Refused by you"
BLOCKED = "Blocked"
DECLINED = "Declined by the bank"
BEING_CONFIRMED = "Being confirmed"
REFUNDED = "Refunded"
PARTLY_REFUNDED = "Partly refunded"
EXPIRED_UNUSED = "Expired unused"
STATUS_WORDS = (
    PAID,
    ALLOWED_NOT_PAID,
    WAITING_APPROVAL,
    APPROVED_NOT_PAID,
    REFUSED_BY_YOU,
    BLOCKED,
    DECLINED,
    BEING_CONFIRMED,
    REFUNDED,
    PARTLY_REFUNDED,
    EXPIRED_UNUSED,
)


def money(minor: int, currency: str = "GEL") -> str:
    """Minor units as "80.00 GEL" [P2]."""
    sign = "-" if minor < 0 else ""
    whole, cents = divmod(abs(minor), 100)
    return f"{sign}{whole}.{cents:02d} {currency}"


def short(secret: str) -> str:
    """The first 8 characters of a token or key id, for output [N16(i)]."""
    return f"{secret[:8]}…"


class StepFailed(Exception):
    """A step did not reach its expected result. Carries the layer's error fields when
    the failure is an error answer of the layer [Q2]."""

    def __init__(
        self,
        message: str,
        *,
        code: str | None = None,
        rule: str | None = None,
        fix: str | None = None,
        request_id: str | None = None,
    ) -> None:
        super().__init__(message)
        self.message = message
        self.code = code
        self.rule = rule
        self.fix = fix
        self.request_id = request_id

    @classmethod
    def from_error(cls, message: str, error: dict[str, Any], request_id: str | None) -> Self:
        """From the layer's error object (section 2.1 of CONTRACTS.md)."""
        return cls(
            message,
            code=_text(error.get("code")),
            rule=_text(error.get("rule")),
            fix=_text(error.get("fix")),
            request_id=_text(error.get("request_id")) or request_id,
        )

    @classmethod
    def from_response(cls, what: str, response: httpx2.Response) -> Self:
        """From an answer the step did not expect; reads the error body when there is one."""
        request_id = response.headers.get("x-request-id")
        error = error_of(response)
        message = f"{what}: HTTP {response.status_code}"
        if error is None:
            return cls(message, request_id=request_id)
        return cls.from_error(message, error, request_id)


def error_of(response: httpx2.Response) -> dict[str, Any] | None:
    """The `error` object of an answer, or None when the body has none."""
    try:
        body = response.json()
    except ValueError:
        return None
    error = body.get("error") if isinstance(body, dict) else None
    return error if isinstance(error, dict) else None


def _text(value: object) -> str | None:
    return value if isinstance(value, str) else None


@dataclass
class Step:
    """One running step; the step body sets `result` (the words after the last colon)."""

    who: str
    what: str
    result: str = "done"


class Steps:
    """Prints numbered steps, one line each, with each step's duration [P11, R7]."""

    def __init__(self, out: TextIO) -> None:
        self.out = out
        self.count = 0

    def say(self, text: str) -> None:
        """An indented line under the current step (an address to open, a summary)."""
        self.out.write(f"   {text}\n")
        self.out.flush()

    def line(self, text: str) -> None:
        self.out.write(f"{text}\n")
        self.out.flush()

    @contextmanager
    def step(self, who: str, what: str) -> Generator[Step]:
        """Run one step: `with steps.step("agent to layer", "list shops") as s: s.result = …`."""
        self.count += 1
        number = self.count
        current = Step(who, what)
        started = time.perf_counter()
        try:
            yield current
        except StepFailed as failure:
            self._failed(number, current, started, failure)
            raise
        except httpx2.TransportError as exc:
            failure = StepFailed(
                f"no answer from {exc.request.url.netloc.decode()}: {type(exc).__name__}"
            )
            self._failed(number, current, started, failure)
            raise failure from None
        self.line(f"{number}. {who}: {what}: {current.result} ({_ms(started)} ms)")

    def _failed(self, number: int, current: Step, started: float, failure: StepFailed) -> None:
        self.line(f"{number}. {current.who}: {current.what}: failed ({_ms(started)} ms)")
        self.say(failure.message)
        self.say(f"code: {failure.code or '-'}")
        self.say(f"rule: {failure.rule or '-'}")
        self.say(f"fix: {failure.fix or '-'}")
        self.say(f"request_id: {failure.request_id or '-'}")


def _ms(started: float) -> int:
    return round((time.perf_counter() - started) * 1000)
