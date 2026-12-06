"""The merchant client: signed UCP REST calls to the configured merchant, verified responses back.

It knows nothing about users. The merchant profile's `endpoint` is never trusted; the base URL comes from settings.
"""

import asyncio
import json
import re
import time
import uuid
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2

from gateway.signing import Message, SignatureError, SigningKey, UnknownKeyError, content_digest, sign, verify_response

REST_PATH = "/ucp/v1"
SIGNATURE_LIFETIME = 300
MAX_ATTEMPTS = 3
MAX_RETRY_WAIT = 10.0


class MerchantError(Exception):
    def __init__(self, status: int, code: str, message: str):
        super().__init__(f"{status} {code}: {message}")
        self.status, self.code, self.message = status, code, message


class MerchantNotTrusted(MerchantError):
    """403 profile_not_trusted: the merchant hasn't approved this agent yet."""


class MerchantRateLimited(MerchantError):
    """429 that outlasted our retries."""


class MerchantResponseRejected(MerchantError):
    """A response whose signature is missing or invalid. It must never reach a tool result."""


class MerchantClient:
    def __init__(
        self,
        base_url: str,
        profile_url: str,
        key: SigningKey,
        http: httpx2.AsyncClient,
        *,
        clock: Callable[[], float] = time.time,
        sleep: Callable[[float], Awaitable[None]] = asyncio.sleep,
    ):
        self._base = base_url.rstrip("/")
        self._agent = f'profile="{profile_url}"'
        self._key = key
        self._http = http
        self._clock = clock
        self._sleep = sleep
        self._merchant_keys: list[dict] | None = None

    async def search(self, query: str, filters: dict | None = None) -> dict:
        body: dict[str, Any] = {"query": query}
        if filters:
            body["filters"] = filters
        return await self._call("POST", "/catalog/search", body)

    async def get_product(self, product_id: str) -> dict:
        return await self._call("POST", "/catalog/product", {"id": product_id})

    async def create_checkout(self, body: dict) -> dict:
        return await self._call("POST", "/checkout-sessions", body, idempotent=True)

    async def get_checkout(self, checkout_id: str) -> dict:
        return await self._call("GET", f"/checkout-sessions/{_segment(checkout_id)}")

    async def update_checkout(self, checkout_id: str, body: dict) -> dict:
        return await self._call("PUT", f"/checkout-sessions/{_segment(checkout_id)}", body, idempotent=True)

    async def cancel_checkout(self, checkout_id: str) -> dict:
        return await self._call("POST", f"/checkout-sessions/{_segment(checkout_id)}/cancel", idempotent=True)

    async def complete_checkout(self, checkout_id: str, body: dict, idempotency_key: str) -> dict:
        return await self._call("POST", f"/checkout-sessions/{_segment(checkout_id)}/complete", body, idempotency_key=idempotency_key)

    async def get_order(self, order_id: str) -> dict:
        return await self._call("GET", f"/orders/{_segment(order_id)}")

    async def merchant_profile(self) -> dict:
        response = await self._http.get(f"{self._base}/.well-known/ucp", headers={"Accept": "application/json"})
        response.raise_for_status()
        profile = response.json()
        self._merchant_keys = list(profile.get("keys", []))
        return profile

    async def _call(self, method: str, path: str, body: dict | None = None, *, idempotent: bool = False,
                    idempotency_key: str | None = None) -> dict:
        # One key per logical write, reused on every retry.
        idempotency_key = idempotency_key or (str(uuid.uuid4()) if idempotent else None)
        content = json.dumps(body, separators=(",", ":"), ensure_ascii=False).encode() if body is not None else None
        for attempt in range(1, MAX_ATTEMPTS + 1):
            response = await self._http.send(self._signed_request(method, path, content, idempotency_key))
            await self._verify(response)
            payload = _json(response)
            if response.status_code == 429 and attempt < MAX_ATTEMPTS:
                await self._sleep(min(_retry_after(response), MAX_RETRY_WAIT))
                continue
            if response.status_code >= 400:
                raise _error(response.status_code, payload)
            return payload
        raise AssertionError("unreachable")

    def _signed_request(self, method: str, path: str, content: bytes | None, idempotency_key: str | None) -> httpx2.Request:
        url = httpx2.URL(f"{self._base}{REST_PATH}{path}")
        headers = {"ucp-agent": self._agent, "request-id": str(uuid.uuid4()), "accept": "application/json"}
        components = ["@method", "@authority", "@path"]
        if url.query:
            components.append("@query")
        if content is not None:
            headers |= {"content-type": "application/json", "content-digest": content_digest(content)}
            components += ["content-digest", "content-type"]
        components.append("ucp-agent")
        if idempotency_key:
            headers["idempotency-key"] = idempotency_key
            components.append("idempotency-key")

        default_port = {"https": 443, "http": 80}[url.scheme]
        authority = url.host if url.port in (None, default_port) else f"{url.host}:{url.port}"
        message = Message(
            method=method,
            authority=authority.lower(),
            path=url.raw_path.decode().split("?", 1)[0],
            query=url.query.decode() or None,
            headers=headers,
        )
        now = int(self._clock())
        headers |= sign(self._key, message, components, created=now, expires=now + SIGNATURE_LIFETIME)
        return self._http.build_request(method, url, headers=headers, content=content)

    async def _verify(self, response: httpx2.Response) -> str:
        """The kid that signed the response. The merchant's profile is re-fetched once on an unknown kid."""
        headers = {k.lower(): v for k, v in response.headers.items()}
        if self._merchant_keys is None:
            await self.merchant_profile()
        try:
            try:
                return verify_response(response.status_code, headers, response.content, self._merchant_keys or [])
            except UnknownKeyError:
                await self.merchant_profile()
                return verify_response(response.status_code, headers, response.content, self._merchant_keys or [])
        except SignatureError as error:
            raise MerchantResponseRejected(response.status_code, "signature_invalid", str(error)) from error


def _json(response: httpx2.Response) -> dict:
    try:
        return response.json()
    except ValueError as error:
        raise MerchantError(response.status_code, "invalid_response", "response body is not JSON") from error


def _segment(value: str) -> str:
    if not re.fullmatch(r"[A-Za-z0-9_.~-]{1,128}", value):
        raise MerchantError(400, "invalid_id", "id has characters a merchant id never has")
    return value


def _retry_after(response: httpx2.Response) -> float:
    try:
        return max(0.0, float(response.headers.get("retry-after", "1")))
    except ValueError:
        return 1.0


def _error(status: int, payload: dict) -> MerchantError:
    code, message = str(payload.get("code", "unknown")), str(payload.get("content", payload.get("message", "")))
    if status == 403 and code == "profile_not_trusted":
        return MerchantNotTrusted(status, code, message)
    if status == 429:
        return MerchantRateLimited(status, code, message)
    return MerchantError(status, code, message)
