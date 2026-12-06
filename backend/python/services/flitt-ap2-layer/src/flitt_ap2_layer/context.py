"""The one object every service reads its dependencies from.

`create_app` builds one `AppContext` and puts it on `app.state.ctx`. A route gets it with
the `Ctx` dependency (or `get_context(request)`); a service function takes it as its first
argument. There is no database session dependency: a service owns its transaction:

    async def do_something(ctx: AppContext, ...) -> ...:
        now = ctx.clock()
        async with ctx.engines.write.begin() as conn:      # BEGIN IMMEDIATE
            row = (await conn.execute(...)).first()
        # build the answer here, after the commit
"""

import time
from collections.abc import Callable
from dataclasses import dataclass, field
from typing import Annotated

import httpx2
from fastapi import Depends, FastAPI, Request
from starlette.templating import Jinja2Templates

from flitt_ap2_layer.db.engine import Engines
from flitt_ap2_layer.keys import ServiceKeys
from flitt_ap2_layer.settings import Settings

type Clock = Callable[[], int]

RECONCILER_FRESH_SECONDS = 120


def system_clock() -> int:
    """Now, in integer Unix seconds (the only time unit the database stores)."""
    return int(time.time())


@dataclass
class Health:
    """Values later tasks feed into `/healthz`; they only set these fields.

    - `reconciler_last_run` (T21): epoch seconds of the last finished reconciler tick.
    - `callbacks_bad_signature` (T13, T21): `count_bad_signature()` on each bad callback.
    - `flitt_last_error`, `flitt_last_error_at` (T13, T16, T21, T23):
      `record_flitt_error(exc, now)` stores the error class name and the time, never the
      message.
    - `card_saved` (T13): whether a card is saved; set from the database at start.
    """

    reconciler_last_run: int | None = None
    callbacks_bad_signature: int = 0
    flitt_last_error: str | None = None
    flitt_last_error_at: int | None = None
    card_saved: bool = False

    def count_bad_signature(self) -> None:
        self.callbacks_bad_signature += 1

    def record_flitt_error(self, exc: BaseException, now: int) -> None:
        self.flitt_last_error = type(exc).__name__
        self.flitt_last_error_at = now


@dataclass
class AppContext:
    settings: Settings
    engines: Engines
    keys: ServiceKeys
    http: httpx2.AsyncClient
    templates: Jinja2Templates
    clock: Clock = system_clock
    health: Health = field(default_factory=Health)
    started_at: int = 0

    def reconciler_ok(self) -> bool:
        """Last run under 2 minutes old, or the service started under 2 minutes ago [Q6]."""
        now = self.clock()
        last = self.health.reconciler_last_run
        if last is not None and now - last < RECONCILER_FRESH_SECONDS:
            return True
        return now - self.started_at < RECONCILER_FRESH_SECONDS


def get_context(source: Request | FastAPI) -> AppContext:
    """The context of the app serving this request (or of the app itself)."""
    app = source.app if isinstance(source, Request) else source
    ctx: AppContext = app.state.ctx
    return ctx


def _context_dependency(request: Request) -> AppContext:
    return get_context(request)


Ctx = Annotated[AppContext, Depends(_context_dependency)]
