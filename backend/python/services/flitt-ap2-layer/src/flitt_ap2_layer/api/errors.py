"""The one error body, `ApiError`, and every exception handler [N16g, Q2, P5, D1 row 6].

Services raise `ApiError`; `Ap2Error` from the package, FastAPI validation errors,
Starlette's 404 and 405, a SQLite busy timeout and any other exception are mapped here.
JSON doors (agent, shop, Flitt, well-known, health, docs) get the JSON body; every other
path is the user door and gets `error.html`.
"""

import uuid
from collections.abc import Mapping
from typing import Any

from fastapi import FastAPI, Request
from fastapi.exceptions import RequestValidationError
from fastapi.responses import HTMLResponse, JSONResponse
from pydantic import BaseModel
from sqlalchemy.exc import OperationalError
from starlette.exceptions import HTTPException as StarletteHTTPException
from starlette.responses import Response

from ap2_mandates.errors import Ap2Error
from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.log import get_logger

REQUEST_ID_HEADER = "X-Request-Id"
CSP = "default-src 'self'; frame-ancestors 'none'"
JSON_DOOR_PREFIXES = (
    "/agent/",
    "/shop/",
    "/flitt/",
    "/.well-known/",
    "/healthz",
    "/docs",
    "/redoc",
    "/openapi.json",
)
# Error codes used only on the user door; they never appear in a JSON body.
SESSION_EXPIRED = "session_expired"
CSRF_INVALID = "csrf_invalid"

PAGE_TEXT: dict[str, str] = {
    ec.NOT_FOUND: "This page does not exist.",
    ec.METHOD_NOT_ALLOWED: "This page does not take that kind of request.",
    ec.REQUEST_INVALID: "The form was not filled in as expected.",
    ec.BUSY: "The service is busy. Wait a moment and try again.",
    ec.INTERNAL_ERROR: "Something went wrong on our side.",
    CSRF_INVALID: "This form has expired. Go back, reload the page and try again.",
    SESSION_EXPIRED: "Your session has ended. Sign in again to continue.",
}
PAGE_DEFAULT = "This request could not be completed."

_log = get_logger("flitt_ap2_layer.api.errors")

# Members of `ApiError.extra` that belong inside the `error` object (D3 row 2).
_INNER = ("expected", "received")


class ApiError(Exception):
    """The one error a service or route raises. `extra` holds per-route ids, which go at
    the top level of the body beside `error` (for example `payment_id`, `receipt`), and
    `expected` / `received`, which go inside it. Never put token text in any of them."""

    def __init__(
        self, status: int, code: str, rule: str | None = None, message: str = "", **extra: Any
    ) -> None:
        super().__init__(message or code)
        self.status = status
        self.code = code
        self.rule = rule
        self.message = message or code
        self.extra = extra


class ErrorObject(BaseModel):
    code: str
    rule: str | None
    message: str
    fix: str
    retryable: bool
    retry_after_seconds: int | None = None
    side_effects: str
    request_id: str
    doc: str
    expected: str | None = None
    received: str | None = None


class ErrorBody(BaseModel):
    """The one error body, declared on the routes for `/docs` [Q12]."""

    error: ErrorObject


ERROR_RESPONSES: dict[int | str, dict[str, Any]] = {
    "4XX": {"model": ErrorBody, "description": "Error (see CONTRACTS.md)"},
    "5XX": {"model": ErrorBody, "description": "Error (see CONTRACTS.md)"},
}


def is_json_door(path: str) -> bool:
    return path.startswith(JSON_DOOR_PREFIXES)


def request_id_of(request: Request) -> str:
    """The id the request-id middleware stored; a new one if it did not run."""
    state = request.scope.setdefault("state", {})
    if "request_id" not in state:
        state["request_id"] = uuid.uuid4().hex
    return str(state["request_id"])


def _public_base_url(request: Request) -> str:
    ctx = getattr(request.app.state, "ctx", None)
    return ctx.settings.public_base_url if ctx is not None else ""


def error_body(
    code: str,
    *,
    request_id: str,
    rule: str | None = None,
    message: str = "",
    extra: Mapping[str, Any] | None = None,
    public_base_url: str = "",
) -> dict[str, Any]:
    """Build the body: `{"error": {...}}` plus any top-level ids from `extra`."""
    entry = ec.info(code)
    extra = dict(extra or {})
    inner: dict[str, Any] = {
        "code": code,
        "rule": rule,
        "message": message or code,
        "fix": entry.fix.replace("<PUBLIC_BASE_URL>", public_base_url),
        "retryable": entry.retryable,
        "side_effects": entry.side_effects,
        "request_id": request_id,
        "doc": ec.doc_anchor(code),
    }
    if entry.retry_after_seconds is not None:
        inner["retry_after_seconds"] = entry.retry_after_seconds
    for name in _INNER:
        value = extra.pop(name, None)
        if value is not None:
            inner[name] = value
    return {"error": inner, **extra}


def error_response(
    request: Request,
    status: int,
    code: str,
    *,
    rule: str | None = None,
    message: str = "",
    extra: Mapping[str, Any] | None = None,
) -> Response:
    """The response for one error: JSON on a JSON door, `error.html` on the user door."""
    request_id = request_id_of(request)
    headers = {REQUEST_ID_HEADER: request_id}
    retry_after = ec.info(code).retry_after_seconds
    if retry_after is not None:
        headers["Retry-After"] = str(retry_after)
    if is_json_door(request.url.path):
        body = error_body(
            code,
            request_id=request_id,
            rule=rule,
            message=message,
            extra=extra,
            public_base_url=_public_base_url(request),
        )
        return JSONResponse(body, status_code=status, headers=headers)
    headers["Content-Security-Policy"] = CSP
    return render_error_page(request, status, code, request_id, headers)


def render_error_page(
    request: Request, status: int, code: str, request_id: str, headers: dict[str, str]
) -> Response:
    context = {
        "status": status,
        "code": code,
        "text": PAGE_TEXT.get(code, PAGE_DEFAULT),
        "request_id": request_id,
        "show_request_id": status >= 500,
        "sign_in": code == SESSION_EXPIRED,
    }
    ctx = getattr(request.app.state, "ctx", None)
    if ctx is None:
        return HTMLResponse(context["text"], status_code=status, headers=headers)
    return ctx.templates.TemplateResponse(
        request, "error.html", context, status_code=status, headers=headers
    )


def _field_path(loc: tuple[Any, ...] | list[Any]) -> str:
    parts = [str(part) for part in loc]
    if parts and parts[0] == "body":
        parts = parts[1:]
    return ".".join(parts) or "body"


async def _api_error(request: Request, exc: Exception) -> Response:
    if not isinstance(exc, ApiError):
        raise exc
    return error_response(
        request, exc.status, exc.code, rule=exc.rule, message=exc.message, extra=exc.extra
    )


async def _ap2_error(request: Request, exc: Exception) -> Response:
    if not isinstance(exc, Ap2Error):
        raise exc
    extra = {"expected": exc.expected, "received": exc.received}
    status = ec.info(exc.code).status
    return error_response(
        request, status, exc.code, rule=exc.rule, message=exc.message, extra=extra
    )


async def _validation_error(request: Request, exc: Exception) -> Response:
    if not isinstance(exc, RequestValidationError):
        raise exc
    errors = exc.errors()
    first = errors[0] if errors else {}
    rule = _field_path(first.get("loc", ()))
    message = str(first.get("msg", "request does not match the schema"))
    return error_response(request, 422, ec.REQUEST_INVALID, rule=rule, message=message)


_HTTP_CODES = {404: ec.NOT_FOUND, 405: ec.METHOD_NOT_ALLOWED}


async def _http_error(request: Request, exc: Exception) -> Response:
    if not isinstance(exc, StarletteHTTPException):
        raise exc
    code = _HTTP_CODES.get(exc.status_code, ec.REQUEST_INVALID)
    if exc.status_code >= 500:
        code = ec.INTERNAL_ERROR
    return error_response(request, exc.status_code, code)


def is_busy(exc: BaseException) -> bool:
    """SQLite gave up waiting for the write lock after `busy_timeout`."""
    return isinstance(exc, OperationalError) and "locked" in str(exc.orig).lower()


async def _database_error(request: Request, exc: Exception) -> Response:
    """A busy timeout answers 503 `busy` [K]; any other database error is a 500."""
    if is_busy(exc):
        _log.warning("database_busy", path=request.url.path)
        return error_response(request, 503, ec.BUSY, message="the database is busy")
    return await _unhandled(request, exc)


async def _unhandled(request: Request, exc: Exception) -> Response:
    """The only catch-all [N16g]: log with the request id and answer 500."""
    _log.exception("unhandled_error", path=request.url.path, error=type(exc).__name__)
    return error_response(request, 500, ec.INTERNAL_ERROR, message="internal error")


def install_error_handlers(app: FastAPI) -> None:
    app.add_exception_handler(ApiError, _api_error)
    app.add_exception_handler(Ap2Error, _ap2_error)
    app.add_exception_handler(RequestValidationError, _validation_error)
    app.add_exception_handler(StarletteHTTPException, _http_error)
    app.add_exception_handler(OperationalError, _database_error)
    app.add_exception_handler(Exception, _unhandled)
