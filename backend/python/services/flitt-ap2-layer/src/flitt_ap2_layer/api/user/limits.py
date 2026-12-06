"""User door: /limits/{proposal_id}, where the person allows or refuses limits [E, P7, R5].

GET shows the proposal in plain sentences, or one line for a decided or expired one.
POST takes `decision` = `allow` or `refuse` with the CSRF token and answers 303 with a
flash: to `/` after a decision, to `/card?next=/limits/{id}` when no card is saved
(D2 row 22), back to the page when nothing changed.
"""

from typing import Annotated, Literal
from urllib.parse import urlencode

from fastapi import APIRouter, Form, Request
from starlette.responses import Response

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.auth_user import PageUser, PostUser, render, to_login
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.services import limits
from flitt_ap2_layer.web.nav import flash, see_other

router = APIRouter()

# Each flash line in Georgian, then English, then its kind. The route joins the two
# languages with a newline into one flash value; base.html shows them as two lines, each
# with its `lang` [P10].
FLASH: dict[str, tuple[str, str, str]] = {
    "confirmed": (
        "ლიმიტები ამოქმედდა. დაბრუნდით ჩატში.",
        "Limits active. Return to your chat.",
        "info",
    ),
    "refused": ("ლიმიტებზე უარი თქვით.", "Limits refused.", "info"),
    "already_confirmed": (
        "ეს ლიმიტები უკვე დადასტურებულია. არაფერი შეცვლილა.",
        "These limits were already allowed. Nothing changed.",
        "info",
    ),
    "already_refused": (
        "ამ ლიმიტებზე უარი უკვე თქვით. არაფერი შეცვლილა.",
        "These limits were already refused. Nothing changed.",
        "info",
    ),
    "expired": (
        "ამ მოთხოვნას ვადა გაუვიდა. სთხოვეთ აგენტს, ლიმიტები თავიდან შემოგთავაზოთ.",
        "This request has expired. Ask your agent to propose limits again.",
        "error",
    ),
    "no_card": ("ჯერ შეინახეთ ბარათი.", "Save a card first.", "error"),
}


def _page(proposal_id: str) -> str:
    return f"/limits/{proposal_id}"


@router.get("/limits/{proposal_id}")
async def limits_page(request: Request, ctx: Ctx, user: PageUser, proposal_id: str) -> Response:
    if user is None:
        return to_login(request)
    view = await limits.page_view(ctx, proposal_id)
    if view is None:
        raise ApiError(404, ec.NOT_FOUND, message="no such proposal")
    card_url = "/card?" + urlencode({"next": _page(proposal_id)})
    return render(ctx, request, "limits.html", {"view": view, "card_url": card_url})


@router.post("/limits/{proposal_id}")
async def decide(
    ctx: Ctx,
    request: Request,
    user: PostUser,
    proposal_id: str,
    decision: Annotated[Literal["allow", "refuse"], Form()],
) -> Response:
    if decision == "allow":
        outcome = await limits.confirm(ctx, proposal_id)
    else:
        outcome = await limits.refuse(ctx, proposal_id)
    if outcome == "not_found":
        raise ApiError(404, ec.NOT_FOUND, message="no such proposal")
    ka, en, kind = FLASH[outcome]
    flash(request, f"{ka}\n{en}", kind)
    if outcome == "no_card":
        return see_other("/card?" + urlencode({"next": _page(proposal_id)}))
    if outcome in ("confirmed", "refused"):
        return see_other("/")
    return see_other(_page(proposal_id))
