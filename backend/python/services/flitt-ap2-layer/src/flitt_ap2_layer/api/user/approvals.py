"""User door: /approvals/{payment_request_id}, where the person approves or refuses one
purchase over the limits [E, F, P6, P7, R8i].

GET shows the purchase from the stored gateway-signed checkout, each broken limit as a
sentence, the budget left, the agent key and the answer time; after a decision it shows
the outcome and refreshes every 2 seconds until the payment is final [P4]. A denied or
unknown request is 404.

POST takes `decision` = `approve` or `refuse` with `csrf_token`, and always answers 303
back to `/approvals/{payment_request_id}` with a flash line [P4, P7].
"""

from typing import Annotated, Literal
from urllib.parse import urlencode

from fastapi import APIRouter, Form, Request
from starlette.responses import Response

from flitt_ap2_layer.api import error_codes as ec
from flitt_ap2_layer.api.auth_user import PageUser, PostUser, render, to_login
from flitt_ap2_layer.api.errors import ApiError
from flitt_ap2_layer.context import Ctx
from flitt_ap2_layer.services import approvals
from flitt_ap2_layer.web.nav import flash, see_other

router = APIRouter()

# Each flash line in Georgian, then English, then its kind. The route joins the two
# languages with a newline into one flash value; base.html shows them as two lines, each
# with its `lang` [P10].
FLASH: dict[str, tuple[str, str, str]] = {
    "approved": (
        "დადასტურებულია. აგენტს ახლა შეუძლია ამ ერთი შენაძენის გადახდა.",
        "Approved. Your agent can now pay for this one purchase.",
        "info",
    ),
    "refused": ("უარი თქვით. თანხა არ გადახდილა.", "Refused. Nothing was paid.", "info"),
    "already_approved": (
        "ეს შენაძენი უკვე დადასტურებულია. არაფერი შეცვლილა.",
        "This purchase was already decided: approved. Nothing changed.",
        "info",
    ),
    "already_refused": (
        "ამ შენაძენზე უარი უკვე თქვით. არაფერი შეცვლილა.",
        "This purchase was already decided: refused. Nothing changed.",
        "info",
    ),
    "expired": (
        "დადასტურების ვადა ამოიწურა. არაფერი შეცვლილა.",
        "This approval has expired. Nothing changed.",
        "error",
    ),
    "no_card": (
        "არ დადასტურდა: ბარათი შენახული არ არის. შეინახეთ ბარათი და შემდეგ დაადასტურეთ.",
        "Not approved: no card is saved. Save a card, then approve.",
        "error",
    ),
    "set_inactive": (
        "არ დადასტურდა: ამ აგენტის ლიმიტები აღარ მოქმედებს.",
        "Not approved: your limits for this agent are no longer active.",
        "error",
    ),
    "set_expired": (
        "არ დადასტურდა: ამ აგენტის ლიმიტებს ვადა გაუვიდა.",
        "Not approved: your limits for this agent have expired.",
        "error",
    ),
}


def page_path(payment_request_id: str) -> str:
    return f"/approvals/{payment_request_id}"


@router.get("/approvals/{payment_request_id}")
async def approval_page(
    request: Request, ctx: Ctx, user: PageUser, payment_request_id: str
) -> Response:
    if user is None:
        return to_login(request)
    view = await approvals.page_view(ctx, payment_request_id)
    if view is None:
        raise ApiError(404, ec.NOT_FOUND, message="no such approval")
    card_url = "/card?" + urlencode({"next": page_path(payment_request_id)})
    return render(ctx, request, "approval.html", {"view": view, "card_url": card_url})


@router.post("/approvals/{payment_request_id}")
async def decide(
    ctx: Ctx,
    request: Request,
    user: PostUser,
    payment_request_id: str,
    decision: Annotated[Literal["approve", "refuse"], Form()],
) -> Response:
    if decision == "approve":
        outcome = await approvals.approve(ctx, payment_request_id)
    else:
        outcome = await approvals.refuse(ctx, payment_request_id)
    if outcome == "not_found":
        raise ApiError(404, ec.NOT_FOUND, message="no such approval")
    ka, en, kind = FLASH[outcome]
    flash(request, f"{ka}\n{en}", kind)
    return see_other(page_path(payment_request_id))
