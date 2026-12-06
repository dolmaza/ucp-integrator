"""User door: /login and POST /logout [E, N7, N16j, P6, P7, R8h].

Sign-in is the simulated demo check: name and password are compared with `DEMO_USER` and
`DEMO_PASSWORD` in constant time. The form carries `next` in a hidden field; it is used only
through `safe_next()`. A failed sign-in renders the form again (401) with
"Wrong name or password".
"""

import secrets
from typing import Annotated

from fastapi import APIRouter, Form, Request
from starlette.responses import Response

from flitt_ap2_layer.api.auth_user import (
    check_csrf,
    end_session,
    render,
    signed_in_user,
    start_session,
)
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.log import get_logger
from flitt_ap2_layer.web.nav import flash, safe_next, see_other

router = APIRouter()

WRONG = "Wrong name or password"

_log = get_logger("flitt_ap2_layer.api.user.auth")


def _same(given: str, expected: str) -> bool:
    return secrets.compare_digest(given.encode(), expected.encode())


@router.get("/login")
async def login_page(request: Request, ctx: Ctx, next: str | None = None) -> Response:
    if signed_in_user(request, ctx) is not None:
        return see_other(safe_next(next))
    return render(ctx, request, "login.html", {"next": safe_next(next, ""), "name": ""})


@router.post("/login")
async def login(
    request: Request,
    ctx: Ctx,
    name: Annotated[str, Form()] = "",
    password: Annotated[str, Form()] = "",
    next: Annotated[str, Form()] = "",
) -> Response:
    await check_csrf(request)
    settings = ctx.settings
    # Both compares always run, so the time does not tell which one failed.
    name_ok = _same(name, settings.demo_user)
    password_ok = _same(password, settings.demo_password.get_secret_value())
    if not (name_ok and password_ok):
        _log.info("sign_in_failed")
        context = {"next": safe_next(next, ""), "name": name, "error": WRONG}
        return render(ctx, request, "login.html", context, status_code=401)
    start_session(request, settings.demo_user, ctx.clock())
    _log.info("signed_in")
    flash(request, "Signed in.")
    return see_other(safe_next(next))


@router.post("/logout")
async def logout(request: Request) -> Response:
    await check_csrf(request)
    end_session(request)
    flash(request, "Signed out.")
    return see_other("/login")
