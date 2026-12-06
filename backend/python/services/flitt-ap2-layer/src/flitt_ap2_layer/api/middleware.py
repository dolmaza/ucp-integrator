"""Plain ASGI middleware [R3]: request id, tunnel filter, the 256 KiB body bound, page headers.

No `BaseHTTPMiddleware`: it would run the app in another task and break cancellation and
context variables. Order in `main.py`, outermost first: request id, tunnel filter, body
bound, page headers, sessions.
"""

import uuid
from urllib.parse import urlsplit

from starlette.datastructures import Headers, MutableHeaders
from starlette.requests import Request
from starlette.types import ASGIApp, Message, Receive, Scope, Send

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.errors import CSP, REQUEST_ID_HEADER, error_response, is_json_door
from flitt_ap2_layer.log import bind_request_id

BODY_LIMIT = 256 * 1024
CALLBACK_PATH = "/flitt/callback"


def host_of(url: str) -> str | None:
    """Lower-case host name of a URL, or None for an empty or host-less URL."""
    return (urlsplit(url).hostname or None) if url else None


def tunnel_host(callback_base_url: str, public_base_url: str) -> str | None:
    """The host the tunnel filter guards: None (filter off) when no callback URL is set or
    when its host equals the public host [Q6]."""
    callback = host_of(callback_base_url)
    if callback is None or callback == host_of(public_base_url):
        return None
    return callback


class RequestIdMiddleware:
    """Gives every request an id, binds it to the log, and sends `X-Request-Id` [Q2]."""

    def __init__(self, app: ASGIApp) -> None:
        self.app = app

    async def __call__(self, scope: Scope, receive: Receive, send: Send) -> None:
        if scope["type"] != "http":
            await self.app(scope, receive, send)
            return
        request_id = uuid.uuid4().hex
        scope.setdefault("state", {})["request_id"] = request_id
        bind_request_id(request_id)

        async def send_with_id(message: Message) -> None:
            if message["type"] == "http.response.start":
                headers = MutableHeaders(scope=message)
                if REQUEST_ID_HEADER not in headers:
                    headers.append(REQUEST_ID_HEADER, request_id)
            await send(message)

        await self.app(scope, receive, send_with_id)


class TunnelFilterMiddleware:
    """Through the tunnel host only `/flitt/callback` exists; everything else is 404 [N11j].

    This also hides `/docs` and `/openapi.json` from outside [Q12].
    """

    def __init__(self, app: ASGIApp, guarded_host: str | None) -> None:
        self.app = app
        self.guarded_host = guarded_host

    async def __call__(self, scope: Scope, receive: Receive, send: Send) -> None:
        if (
            scope["type"] == "http"
            and self.guarded_host is not None
            and scope["path"] != CALLBACK_PATH
            and host_of("//" + Headers(scope=scope).get("host", "")) == self.guarded_host
        ):
            response = error_response(Request(scope), 404, ec.NOT_FOUND)
            await response(scope, receive, send)
            return
        await self.app(scope, receive, send)


class BodyLimitMiddleware:
    """Refuses a body over `limit` bytes with 400 `request_invalid`, rule `body.size`
    (D3 row 1), before any route reads it. The body is read here and replayed."""

    def __init__(self, app: ASGIApp, limit: int = BODY_LIMIT) -> None:
        self.app = app
        self.limit = limit

    async def _refuse(self, scope: Scope, receive: Receive, send: Send) -> None:
        response = error_response(
            Request(scope),
            400,
            ec.REQUEST_INVALID,
            rule=ec.RULE_BODY_SIZE,
            message=f"the body is larger than {self.limit} bytes",
        )
        await response(scope, receive, send)

    async def __call__(self, scope: Scope, receive: Receive, send: Send) -> None:
        if scope["type"] != "http":
            await self.app(scope, receive, send)
            return
        declared = Headers(scope=scope).get("content-length")
        if declared is not None and declared.isdigit() and int(declared) > self.limit:
            await self._refuse(scope, receive, send)
            return
        chunks: list[bytes] = []
        size = 0
        ended: Message | None = None
        while True:
            message = await receive()
            if message["type"] != "http.request":
                ended = message  # client went away; replay it after the body
                break
            chunk = message.get("body", b"")
            size += len(chunk)
            if size > self.limit:
                await self._refuse(scope, receive, send)
                return
            chunks.append(chunk)
            if not message.get("more_body", False):
                break
        replay: list[Message] = [{"type": "http.request", "body": b"".join(chunks)}]
        if ended is not None:
            replay.append(ended)

        async def replay_receive() -> Message:
            if replay:
                return replay.pop(0)
            return await receive()

        await self.app(scope, replay_receive, send)


class PageHeadersMiddleware:
    """`Content-Security-Policy: default-src 'self'; frame-ancestors 'none'` on every page
    of the user door [R8h]. JSON doors and `/docs` are left alone."""

    def __init__(self, app: ASGIApp) -> None:
        self.app = app

    async def __call__(self, scope: Scope, receive: Receive, send: Send) -> None:
        if scope["type"] != "http" or is_json_door(scope["path"]):
            await self.app(scope, receive, send)
            return

        async def send_with_csp(message: Message) -> None:
            if message["type"] == "http.response.start":
                headers = MutableHeaders(scope=message)
                if "content-security-policy" not in headers:
                    headers.append("Content-Security-Policy", CSP)
            await send(message)

        await self.app(scope, receive, send_with_csp)
