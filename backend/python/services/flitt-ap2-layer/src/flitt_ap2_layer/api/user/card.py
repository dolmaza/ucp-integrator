"""User door: /card and /card/return [E, N11b, N16c, N16g, P4, P7, Q7].

`/card` shows the card in one of its states and starts a save. While the newest card is
`pending` the page refreshes every 2 seconds and each view reads the save order's status
from Flitt, so a card is saved without any server callback (the tunnel may be down).

`/card/return` is Flitt's `response_url`. Flitt's browser POST is cross-site, so it has no
session cookie and no CSRF token. Its form (which carries the saved-card token) is checked
with the Flitt signature and never logged, echoed or stored; a good one only triggers the
status read of its order. It always answers 303 to `/card`.
"""

from typing import Annotated

from fastapi import APIRouter, Form, Request
from starlette.responses import Response

from flitt_ap2_layer.api.auth_user import PageUser, PostUser, render, to_login
from flitt_ap2_layer.api.flitt import parse_flitt_fields, signed_order_id
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.flitt.models import SAVE_LIFETIME_SECONDS
from flitt_ap2_layer.log import get_logger
from flitt_ap2_layer.services import cards as card_service
from flitt_ap2_layer.web.nav import flash, safe_next, see_other

router = APIRouter()

NEXT_KEY = "card_next"

_log = get_logger("flitt_ap2_layer.api.user.card")


@router.get("/card")
async def card_page(
    request: Request, ctx: Ctx, user: PageUser, next: str | None = None
) -> Response:
    if user is None:
        return to_login(request)
    view = await card_service.card_view(ctx)
    latest = view.latest
    now = ctx.clock()
    if (
        latest is not None
        and latest.state == card_service.PENDING
        and now - latest.created_at < SAVE_LIFETIME_SECONDS
    ):
        if await card_service.settle_save_order(ctx, latest.flitt_order_id) != card_service.PENDING:
            view = await card_service.card_view(ctx)
            latest = view.latest
    pending = latest is not None and latest.state == card_service.PENDING
    stale = latest is not None and (
        (pending and now - latest.created_at >= SAVE_LIFETIME_SECONDS)
        or (latest.state == card_service.EXPIRED and latest.saved_at is None)
    )
    if stale:
        pending = False
    next_path = safe_next(next, "") or safe_next(request.session.get(NEXT_KEY), "")
    continue_to = ""
    if view.saved is not None and not pending and next_path:
        continue_to = next_path
        request.session.pop(NEXT_KEY, None)
    context = {
        "saved": view.saved,
        "pending": pending,
        "stale": stale,
        "failure_reason": view.failure_reason if latest and latest.state == "failed" else None,
        "real_mode": ctx.settings.flitt_card_mode == "real",
        "next": next_path,
        "continue_to": continue_to,
    }
    return render(ctx, request, "card.html", context)


@router.post("/card")
async def save_card(
    request: Request, ctx: Ctx, user: PostUser, next: Annotated[str, Form()] = ""
) -> Response:
    next_path = safe_next(next, "")
    start = await card_service.start_save(ctx)
    if start.state == card_service.SAVED:
        flash(request, "Simulated card saved.")
        return see_other(next_path or "/card")
    if start.state == card_service.FAILED or start.checkout_url is None:
        flash(request, f"The card was not saved: {start.failure_reason}", "error")
        return see_other("/card")
    if next_path:
        request.session[NEXT_KEY] = next_path
    return see_other(start.checkout_url)


@router.api_route("/card/return", methods=["GET", "POST"])
async def card_return(request: Request, ctx: Ctx) -> Response:
    if request.method == "POST":
        body = await request.body()
        fields = parse_flitt_fields(body, request.headers.get("content-type", ""))
    else:
        fields = dict(request.query_params) or None
    if fields is not None or request.method == "POST":
        order_id = signed_order_id(fields, ctx.settings.flitt_secret_key.get_secret_value())
        if order_id is None:
            ctx.health.count_bad_signature()
            _log.warning("card_return_bad_signature")
        else:
            state = await card_service.settle_save_order(ctx, order_id)
            _log.info("card_return", order_id=order_id, state=state)
    return see_other("/card")
