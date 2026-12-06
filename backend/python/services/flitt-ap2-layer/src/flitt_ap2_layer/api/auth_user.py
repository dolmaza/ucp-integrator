"""Session and CSRF for the user door [E, N11b, N16j, P5, P6, D3 rows 30 and 31].

The session is Starlette's signed cookie (`ap2_session`). Sign-in stores:
- `user`: the demo user name (base.html reads it);
- `sid`: a random session id, new at every sign-in [N16j];
- `signed_in_at`: epoch seconds; the session ends `SESSION_TTL_SECONDS` after sign-in;
- `csrf`: the CSRF token (see `web/csrf.py`), new at every sign-in.

How a page route uses this:

    @router.get("/thing")
    async def thing(request: Request, ctx: Ctx, user: PageUser) -> Response:
        if user is None:
            return to_login(request)               # GET without a session: 303 to /login
        return render(ctx, request, "thing.html", {...})

    @router.post("/thing")
    async def do_thing(request: Request, ctx: Ctx, user: PostUser) -> Response:
        ...                                         # session and CSRF already checked

`PostUser` answers a POST without a session with `error.html` and a sign-in link (401
`session_expired`), and a POST without a valid `csrf_token` field with 403 `csrf_invalid`.
`render` passes `csrf_token` to every template, as base.html's sign-out form needs it.
"""

import secrets
from collections.abc import Mapping
from typing import Annotated, Any
from urllib.parse import urlencode

from fastapi import Depends, Request
from starlette.responses import Response

from flitt_ap2_layer.api.errors import CSRF_INVALID, SESSION_EXPIRED, ApiError
from flitt_ap2_layer.context import AppContext, Ctx
from flitt_ap2_layer.web import csrf
from flitt_ap2_layer.web.nav import see_other

USER_KEY = "user"
SID_KEY = "sid"
SIGNED_IN_AT_KEY = "signed_in_at"


def start_session(request: Request, user: str, now: int) -> None:
    """Sign in: drop everything the old session held and start a new one with a new id
    and a new CSRF token [N16j]."""
    request.session.clear()
    request.session[SID_KEY] = secrets.token_urlsafe(32)
    request.session[USER_KEY] = user
    request.session[SIGNED_IN_AT_KEY] = now
    csrf.new_token(request)


def end_session(request: Request) -> None:
    request.session.clear()


def signed_in_user(request: Request, ctx: AppContext) -> str | None:
    """The signed-in user, or None when there is no session or it is older than
    `SESSION_TTL_SECONDS` [P6]."""
    session = request.session
    user = session.get(USER_KEY)
    started = session.get(SIGNED_IN_AT_KEY)
    if not isinstance(user, str) or not user or not isinstance(started, int):
        return None
    if ctx.clock() - started >= ctx.settings.session_ttl_seconds:
        return None
    return user


async def check_csrf(request: Request) -> None:
    """Refuse a POST whose `csrf_token` field does not match the session (403)."""
    form = await request.form()
    if not csrf.is_valid(request, form.get(csrf.FIELD)):
        raise ApiError(403, CSRF_INVALID, message="the form's CSRF token is missing or wrong")


def _page_user(request: Request, ctx: Ctx) -> str | None:
    return signed_in_user(request, ctx)


async def _post_user(request: Request, ctx: Ctx) -> str:
    user = signed_in_user(request, ctx)
    if user is None:
        raise ApiError(401, SESSION_EXPIRED, message="no session")
    await check_csrf(request)
    return user


PageUser = Annotated[str | None, Depends(_page_user)]
"""The signed-in user of a GET page, or None (then answer `to_login(request)`)."""

PostUser = Annotated[str, Depends(_post_user)]
"""The signed-in user of a page POST whose CSRF token was checked."""


def login_url(next_path: str) -> str:
    return "/login?" + urlencode({"next": next_path})


def to_login(request: Request) -> Response:
    """303 to `/login?next=<this path and query>` (D3 row 30)."""
    here = request.url.path
    if request.url.query:
        here += "?" + request.url.query
    return see_other(login_url(here))


def render(
    ctx: AppContext,
    request: Request,
    name: str,
    context: Mapping[str, Any] | None = None,
    *,
    status_code: int = 200,
) -> Response:
    """Render a page template with `csrf_token` in its context."""
    data: dict[str, Any] = {"csrf_token": csrf.token_for(request), **(context or {})}
    return ctx.templates.TemplateResponse(request, name, data, status_code=status_code)
