"""User door: `/demo` [E, P7, P8, G; part 03 9.7 and 10.6].

GET shows the decline switch as "armed for the next charge" or "off", and one line with the
card (saved or not, real or simulated) and the three Flitt modes. POST sets the switch to
the state the form names (`armed` = `1` or `0`) and answers 303 to `/demo` with a flash.

The switch is the row `flags.name = 'decline_next'` (`'1'` armed, `'0'` off). The charge
path consumes it with a gated UPDATE (`services/charges.py`), so exactly one charge is
declined. The POST names the wanted state instead of flipping it, so a second press of the
same button changes nothing (D3 row 32); only a real change writes an audit entry.
"""

from typing import Annotated

from fastapi import APIRouter, Form, Request
from sqlalchemy import select
from sqlalchemy.dialects.sqlite import insert
from starlette.responses import Response

from flitt_ap2_layer.api.auth_user import PageUser, PostUser, render, to_login
from flitt_ap2_layer.context import AppContext, Ctx
from flitt_ap2_layer.db import audit
from flitt_ap2_layer.db.schema import flags
from flitt_ap2_layer.services import cards as card_service
from flitt_ap2_layer.services.charges import DECLINE_FLAG
from flitt_ap2_layer.web.nav import flash, see_other

router = APIRouter()

ARMED = "armed for the next charge"
OFF = "off"
ACTION_ARMED = "decline_switch_armed"
ACTION_OFF = "decline_switch_off"


async def decline_armed(ctx: AppContext) -> bool:
    """Whether the decline switch is armed (read engine)."""
    async with ctx.engines.read.connect() as conn:
        value = (
            await conn.execute(select(flags.c.value).where(flags.c.name == DECLINE_FLAG))
        ).scalar_one_or_none()
    return value == "1"


async def set_decline(ctx: AppContext, armed: bool) -> bool:
    """Set the switch; True when it changed. The upsert is gated on a different value, so
    the audit entry is written only for a real change, in the same transaction."""
    value = "1" if armed else "0"
    stmt = insert(flags).values(name=DECLINE_FLAG, value=value)
    stmt = stmt.on_conflict_do_update(
        index_elements=[flags.c.name],
        set_={"value": value},
        where=flags.c.value != value,
    ).returning(flags.c.name)
    async with ctx.engines.write.begin() as conn:
        if (await conn.execute(stmt)).first() is None:
            return False
        await audit.append(
            conn,
            at=ctx.clock(),
            actor=audit.ACTOR_USER,
            action=ACTION_ARMED if armed else ACTION_OFF,
            subject=DECLINE_FLAG,
            decision=value,
        )
    return True


@router.get("/demo")
async def demo_page(request: Request, ctx: Ctx, user: PageUser) -> Response:
    if user is None:
        return to_login(request)
    armed = await decline_armed(ctx)
    settings = ctx.settings
    context = {
        "armed": armed,
        "switch": ARMED if armed else OFF,
        "card": (await card_service.card_view(ctx)).saved,
        "card_mode": settings.flitt_card_mode,
        "charge_mode": settings.flitt_charge_mode,
        "refund_mode": settings.flitt_refund_mode,
    }
    return render(ctx, request, "demo.html", context)


@router.post("/demo")
async def toggle_decline(
    request: Request, ctx: Ctx, user: PostUser, armed: Annotated[str, Form()] = "0"
) -> Response:
    want = armed == "1"
    changed = await set_decline(ctx, want)
    if want:
        text = "The next charge will be declined." if changed else "Already armed."
    else:
        text = "Decline switch is off." if changed else "Already off."
    flash(request, text)
    return see_other("/demo")
