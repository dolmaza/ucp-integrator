"""The Flitt gateway interface and its real implementation over `httpx2` (spec part 03, 10.2).

No call is retried here: a charge is never retried, and the retries of a status read
(reconciler) and of a reversal (same `reverse_id`) belong to the caller.
"""

import time
from collections.abc import Callable
from dataclasses import dataclass
from typing import Protocol

import httpx2
import structlog

from flitt_ap2_layer.flitt.models import (
    CALLBACK_PATH,
    CARD_RETURN_PATH,
    CURRENCY,
    ORDER_DESC,
    SAVE_AMOUNT,
    SAVE_LIFETIME_SECONDS,
    FlittBadAnswer,
    FlittError,
    FlittRejected,
    FlittUnknown,
    FlittUnreachable,
    OrderResult,
    ReverseResult,
    SaveOrder,
    parse_charge,
    parse_reverse,
    parse_save_order,
    parse_status,
)
from flitt_ap2_layer.flitt.signature import build_signature

log = structlog.get_logger()


class FlittGateway(Protocol):
    """The four Flitt operations. Real and simulated implementations both meet it."""

    async def create_save_order(self, order_id: str) -> SaveOrder:
        """Create a card-save order (1.00 GEL verification, `required_rectoken=Y`)."""
        ...

    async def recurring(self, *, order_id: str, amount: int, rectoken: str) -> OrderResult:
        """Charge a saved card by its token. Never retried."""
        ...

    async def status(
        self,
        order_id: str,
        *,
        expected_amount: int | None = None,
        read_timeout: float | None = None,
    ) -> OrderResult:
        """Read an order's status. `expected_amount`, when given, must equal the answer's."""
        ...

    async def reverse(self, *, order_id: str, amount: int, reverse_id: str) -> ReverseResult:
        """Reverse `amount` of an order; `reverse_id` makes a repeat safe."""
        ...


class FlittClient:
    """The real gateway. The caller owns `http` (and its transport) and closes it."""

    def __init__(
        self,
        *,
        http: httpx2.AsyncClient,
        base_url: str,
        merchant_id: int,
        secret_key: str,
        public_base_url: str,
        callback_base_url: str = "",
        connect_timeout: float = 2.0,
        read_timeout: float = 5.0,
        save_timeout: float = 10.0,
        clock: Callable[[], float] = time.monotonic,
    ) -> None:
        self._http = http
        self._base_url = base_url.rstrip("/")
        self._merchant_id = merchant_id
        self._secret = secret_key
        self._response_url = public_base_url.rstrip("/") + CARD_RETURN_PATH
        # Decision D3 row 45: no callback base URL means no `server_callback_url` field.
        self._callback_url = (
            callback_base_url.rstrip("/") + CALLBACK_PATH if callback_base_url else None
        )
        self._connect_timeout = connect_timeout
        self._read_timeout = read_timeout
        self._save_timeout = save_timeout
        self._clock = clock

    # -- calls ---------------------------------------------------------------

    async def create_save_order(self, order_id: str) -> SaveOrder:
        params: dict[str, object] = {
            "order_id": order_id,
            "merchant_id": self._merchant_id,
            "order_desc": ORDER_DESC,
            "amount": SAVE_AMOUNT,
            "currency": CURRENCY,
            "required_rectoken": "Y",
            "verification": "Y",
            "response_url": self._response_url,
            "lifetime": SAVE_LIFETIME_SECONDS,
        }
        self._add_callback(params)
        timeout = httpx2.Timeout(self._save_timeout, connect=self._connect_timeout)
        return await self._call(
            "save_order",
            "/api/checkout/url",
            params,
            timeout,
            lambda body: parse_save_order(body, order_id=order_id),
            outcome_of=lambda r: "created",
        )

    async def recurring(self, *, order_id: str, amount: int, rectoken: str) -> OrderResult:
        params: dict[str, object] = {
            "order_id": order_id,
            "merchant_id": self._merchant_id,
            "order_desc": ORDER_DESC,
            "amount": amount,
            "currency": CURRENCY,
            "rectoken": rectoken,
        }
        self._add_callback(params)
        return await self._call(
            "recurring",
            "/api/recurring",
            params,
            self._timeout(None),
            lambda body: parse_charge(
                body, secret=self._secret, order_id=order_id, amount=amount, rectoken=rectoken
            ),
            outcome_of=lambda r: r.outcome.value,
            mismatch_of=lambda r: r.mismatch,
        )

    async def status(
        self,
        order_id: str,
        *,
        expected_amount: int | None = None,
        read_timeout: float | None = None,
    ) -> OrderResult:
        params: dict[str, object] = {"order_id": order_id, "merchant_id": self._merchant_id}
        return await self._call(
            "status",
            "/api/status/order_id",
            params,
            self._timeout(read_timeout),
            lambda body: parse_status(
                body, secret=self._secret, order_id=order_id, expected_amount=expected_amount
            ),
            outcome_of=lambda r: r.outcome.value,
            mismatch_of=lambda r: r.mismatch,
        )

    async def reverse(self, *, order_id: str, amount: int, reverse_id: str) -> ReverseResult:
        params: dict[str, object] = {
            "order_id": order_id,
            "merchant_id": self._merchant_id,
            "amount": amount,
            "currency": CURRENCY,
            "reverse_id": reverse_id,
        }
        return await self._call(
            "reverse",
            "/api/reverse/order_id",
            params,
            self._timeout(None),
            lambda body: parse_reverse(
                body, secret=self._secret, order_id=order_id, reverse_id=reverse_id
            ),
            outcome_of=lambda r: r.outcome.value,
            mismatch_of=lambda r: r.mismatch,
        )

    # -- plumbing ------------------------------------------------------------

    def _add_callback(self, params: dict[str, object]) -> None:
        if self._callback_url is not None:
            params["server_callback_url"] = self._callback_url

    def _timeout(self, read_timeout: float | None) -> httpx2.Timeout:
        read = self._read_timeout if read_timeout is None else read_timeout
        return httpx2.Timeout(read, connect=self._connect_timeout)

    async def _call[R](
        self,
        op: str,
        path: str,
        params: dict[str, object],
        timeout: httpx2.Timeout,
        parse: Callable[[bytes], R],
        *,
        outcome_of: Callable[[R], str],
        mismatch_of: Callable[[R], str | None] = lambda r: None,
    ) -> R:
        order_id = str(params["order_id"])
        signed = {**params, "signature": build_signature(params, self._secret)}
        started = self._clock()
        http_status: int | None = None
        try:
            try:
                response = await self._http.post(
                    self._base_url + path, json={"request": signed}, timeout=timeout
                )
            except httpx2.ConnectError as exc:
                raise FlittUnreachable("Flitt refused the connection; nothing was sent") from exc
            except httpx2.TimeoutException as exc:
                raise FlittUnknown(f"Flitt call timed out ({type(exc).__name__})") from exc
            except httpx2.HTTPError as exc:
                raise FlittUnknown(f"Flitt call failed ({type(exc).__name__})") from exc
            http_status = response.status_code
            if http_status >= 500:
                raise FlittUnknown(f"Flitt answered HTTP {http_status}")
            # A 4xx failure body with an error code still raises `FlittRejected` here.
            result = parse(response.content)
            if not 200 <= http_status < 300:
                raise FlittBadAnswer(f"Flitt answered HTTP {http_status}")
        except FlittError as exc:
            self._log_error(op, order_id, started, http_status, exc)
            raise
        mismatch = mismatch_of(result)
        fields = {
            "op": op,
            "order_id": order_id,
            "duration_ms": self._duration_ms(started),
            "outcome": outcome_of(result),
            "http_status": http_status,
        }
        if mismatch is not None:
            log.error("flitt_call", **fields, mismatch=mismatch)
        else:
            log.info("flitt_call", **fields)
        return result

    def _duration_ms(self, started: float) -> int:
        return round((self._clock() - started) * 1000)

    def _log_error(
        self, op: str, order_id: str, started: float, http_status: int | None, exc: FlittError
    ) -> None:
        fields: dict[str, object] = {
            "op": op,
            "order_id": order_id,
            "duration_ms": self._duration_ms(started),
            "outcome": type(exc).__name__,
            "http_status": http_status,
        }
        if isinstance(exc, FlittRejected):
            fields["error_code"] = exc.code
        log.warning("flitt_call", **fields)


@dataclass(frozen=True, slots=True)
class FlittGateways:
    """The gateway for each operation, picked by the three mode settings (spec 10.5).

    Card saves and their status reads use `card`; charges and their status reads use `charge`;
    reversals and their status reads use `refund_for(...)`.
    """

    card: FlittGateway
    charge: FlittGateway
    refund: FlittGateway
    simulated: FlittGateway

    def refund_for(self, *, payment_simulated: bool) -> FlittGateway:
        """A refund of a simulated payment is always simulated (spec 10.5)."""
        return self.simulated if payment_simulated else self.refund


def route_gateways(
    *,
    card_mode: str,
    charge_mode: str,
    refund_mode: str,
    real: FlittGateway,
    simulated: FlittGateway,
) -> FlittGateways:
    """Route each operation to `real` or `simulated`. A bad mode value raises `ValueError`."""

    def pick(name: str, mode: str) -> FlittGateway:
        if mode == "real":
            return real
        if mode == "simulated":
            return simulated
        raise ValueError(f"{name} must be 'real' or 'simulated', not {mode!r}")

    return FlittGateways(
        card=pick("FLITT_CARD_MODE", card_mode),
        charge=pick("FLITT_CHARGE_MODE", charge_mode),
        refund=pick("FLITT_REFUND_MODE", refund_mode),
        simulated=simulated,
    )
