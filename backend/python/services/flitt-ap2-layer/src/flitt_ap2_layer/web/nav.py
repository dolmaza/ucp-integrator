"""Redirects and flash lines for pages [P4], and `safe_next` [R8h]."""

from typing import Any

from fastapi import Request
from starlette.responses import RedirectResponse

FLASH_KEY = "_flash"


def safe_next(value: str | None, default: str = "/") -> str:
    """Accept only a local path: one leading `/`, no second `/` after it, no backslash and
    no control character. Anything else (an absolute URL, `//host`, `/\\host`) gives
    `default`."""
    if (
        not value
        or not value.startswith("/")
        or value.startswith("//")
        or "\\" in value
        or any(ord(ch) < 0x20 or ord(ch) == 0x7F for ch in value)
    ):
        return default
    return value


def see_other(url: str) -> RedirectResponse:
    """Every page POST answers 303 to a named page [P4]."""
    return RedirectResponse(url, status_code=303)


def flash(request: Request, text: str, kind: str = "info") -> None:
    """Queue one flash line for the next page the session sees."""
    queued: list[dict[str, Any]] = list(request.session.get(FLASH_KEY, []))
    queued.append({"text": text, "kind": kind})
    request.session[FLASH_KEY] = queued


def pop_flashes(request: Request) -> list[dict[str, Any]]:
    """Take the queued flash lines (base.html calls this once per page)."""
    if "session" not in request.scope:
        return []
    return list(request.session.pop(FLASH_KEY, []))
