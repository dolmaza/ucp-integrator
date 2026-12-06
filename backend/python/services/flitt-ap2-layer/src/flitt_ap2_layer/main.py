"""The app factory, its lifespan, the router list and the middleware [R3, Q2, Q12, N5].

`uvicorn flitt_ap2_layer.main:app` reads settings from the environment, runs the
start-up checks (exit status 2 on any problem) and builds the app on first access of
`app`, so importing this module in tests has no side effects.
"""

import asyncio
import contextlib
from collections.abc import AsyncGenerator
from pathlib import Path

import httpx2
from fastapi import FastAPI
from fastapi.staticfiles import StaticFiles
from sqlalchemy import select
from starlette.middleware import Middleware
from starlette.middleware.sessions import SessionMiddleware
from starlette.templating import Jinja2Templates

from flitt_ap2_layer.api import errors as api_errors
from flitt_ap2_layer.api import flitt, wellknown
from flitt_ap2_layer.api.agent import limits as agent_limits
from flitt_ap2_layer.api.agent import payments as agent_payments
from flitt_ap2_layer.api.agent import shops as agent_shops
from flitt_ap2_layer.api.middleware import (
    BodyLimitMiddleware,
    PageHeadersMiddleware,
    RequestIdMiddleware,
    TunnelFilterMiddleware,
    tunnel_host,
)
from flitt_ap2_layer.api.shop import charges as shop_charges
from flitt_ap2_layer.api.shop import refunds as shop_refunds
from flitt_ap2_layer.api.shop import void as shop_void
from flitt_ap2_layer.api.user import approvals, audit, auth, card, demo, home
from flitt_ap2_layer.api.user import limits as user_limits
from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.db.engine import init_schema, make_engines
from flitt_ap2_layer.db.schema import cards
from flitt_ap2_layer.keys import load_keys
from flitt_ap2_layer.log import configure_logging, get_logger
from flitt_ap2_layer.loops import Tick, background_ticks
from flitt_ap2_layer.settings import Settings
from flitt_ap2_layer.startup import check_or_exit, load_settings
from flitt_ap2_layer.web import filters, nav

WEB_DIR = Path(__file__).parent / "web"
SESSION_COOKIE = "ap2_session"

_log = get_logger("flitt_ap2_layer.main")


def make_templates() -> Jinja2Templates:
    templates = Jinja2Templates(directory=WEB_DIR / "templates")
    filters.register(templates.env)
    globals_: dict[str, object] = templates.env.globals  # ty: ignore[invalid-assignment] - jinja2 types globals narrowly
    globals_["pop_flashes"] = nav.pop_flashes
    return templates


async def _run_tick(ctx: AppContext, tick: Tick) -> None:
    """Run one background tick now and then every interval; an error is logged and the
    tick runs again at the next interval."""
    while True:
        try:
            await tick(ctx)
        except asyncio.CancelledError:
            raise
        except Exception:
            _log.exception("background_tick_failed", tick=getattr(tick, "__name__", "tick"))
        await asyncio.sleep(ctx.settings.reconciler_interval_seconds)


@contextlib.asynccontextmanager
async def lifespan(app: FastAPI) -> AsyncGenerator[None]:
    ctx = get_context(app)
    await init_schema(ctx.engines)
    async with ctx.engines.read.connect() as conn:
        saved = await conn.execute(select(cards.c.id).where(cards.c.state == "saved").limit(1))
        ctx.health.card_saved = saved.first() is not None
    ctx.started_at = ctx.clock()
    tasks = [asyncio.create_task(_run_tick(ctx, tick)) for tick in background_ticks()]
    try:
        yield
    finally:
        for task in tasks:
            task.cancel()
        await asyncio.gather(*tasks, return_exceptions=True)
        await ctx.http.aclose()
        await ctx.engines.dispose()


def create_app(
    settings: Settings, *, http_transport: httpx2.AsyncBaseTransport | None = None
) -> FastAPI:
    """Build the app. `http_transport`, when given, carries every outgoing call (D4 row 26).

    Builds the context at once (engines do not connect until used; missing keys are
    created); the lifespan creates the schema and starts the background ticks.
    """
    configure_logging()
    ctx = AppContext(
        settings=settings,
        engines=make_engines(settings.database_url),
        keys=load_keys(settings.keys_dir),
        http=httpx2.AsyncClient(
            transport=http_transport,
            timeout=httpx2.Timeout(
                settings.flitt_read_timeout_seconds,
                connect=settings.flitt_connect_timeout_seconds,
            ),
        ),
        templates=make_templates(),
    )
    middleware = [
        Middleware(RequestIdMiddleware),
        Middleware(
            TunnelFilterMiddleware,
            guarded_host=tunnel_host(settings.flitt_callback_base_url, settings.public_base_url),
        ),
        Middleware(BodyLimitMiddleware),
        Middleware(PageHeadersMiddleware),
        Middleware(
            SessionMiddleware,
            secret_key=settings.session_secret.get_secret_value(),
            session_cookie=SESSION_COOKIE,
            max_age=settings.session_ttl_seconds,
            same_site="lax",
        ),
    ]
    app = FastAPI(title="Flitt AP2 layer", lifespan=lifespan, middleware=middleware)
    app.state.ctx = ctx
    api_errors.install_error_handlers(app)

    json_errors = api_errors.ERROR_RESPONSES
    app.include_router(wellknown.router, tags=["well-known"], responses=json_errors)
    for router in (agent_shops.router, agent_limits.router, agent_payments.router):
        app.include_router(router, prefix="/agent/v1", tags=["agent"], responses=json_errors)
    for router in (shop_charges.router, shop_void.router, shop_refunds.router):
        app.include_router(router, prefix="/shop/v1", tags=["shop"], responses=json_errors)
    app.include_router(flitt.router, tags=["flitt"], responses=json_errors)
    for router in (
        auth.router,
        card.router,
        user_limits.router,
        approvals.router,
        audit.router,
        demo.router,
        home.router,
    ):
        app.include_router(router, include_in_schema=False)
    app.mount("/static", StaticFiles(directory=WEB_DIR / "static"), name="static")
    return app


_app: FastAPI | None = None


def __getattr__(name: str) -> FastAPI:
    """`main.app` for uvicorn: settings from the environment, start-up checks, then the app."""
    global _app
    if name != "app":
        raise AttributeError(name)
    if _app is None:
        configure_logging()
        settings = load_settings()
        check_or_exit(settings)
        _app = create_app(settings)
    return _app
