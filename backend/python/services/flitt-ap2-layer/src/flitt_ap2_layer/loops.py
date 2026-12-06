"""Background ticks run by the app's lifespan. T21 fills `background_ticks`.

Each tick is an async function taking the `AppContext`. The lifespan runs every tick once
at start, then every `RECONCILER_INTERVAL_SECONDS`. A tick that raises is logged and runs
again at the next interval; ticks are cancelled at shutdown.
"""

from collections.abc import Awaitable, Callable

from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.services import reconciler

type Tick = Callable[[AppContext], Awaitable[None]]


def background_ticks() -> list[Tick]:
    """The ticks to run: the reconciler (T21)."""
    return [reconciler.tick]
