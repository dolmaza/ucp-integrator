"""Shared fixtures for the service's tests.

- `make_settings(**overrides)`: valid settings on a temporary data directory, with a
  development registry file, never reading `.env`.
- `clock`: a `FixedClock` (call it for now; `clock.now = ...` or `clock.advance(s)`).
- `make_app(settings=None, transport=None)`: an app on those settings, its lifespan
  running, its clock replaced by `clock`.
- `app`, `ctx`, `client`: the app, its `AppContext`, and an `httpx2.AsyncClient` on
  `ASGITransport` (base URL `http://localhost:8090`).
"""

from collections.abc import AsyncIterator, Callable
from contextlib import AsyncExitStack
from pathlib import Path
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI

from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.main import create_app
from flitt_ap2_layer.settings import Settings

START = 1_796_552_100  # 2026-12-06T10:15:00Z

DEV_REGISTRY = """
[[shop]]
id = "mock-gateway-a.localhost"
name = "Shop A"
website = "http://mock-gateway-a.localhost:8091"
gateway_url = "http://mock-gateway-a.localhost:8091"
gateway_profile_url = "http://mock-gateway-a.localhost:8091/.well-known/ucp"
shop_key_sha256 = "c4def98bbf291102c40130938a9bc5a9a94515502f8e3efa2fa7270a6c532093"
"""


class FixedClock:
    """A clock that moves only when a test moves it."""

    def __init__(self, now: int = START) -> None:
        self.now = now

    def __call__(self) -> int:
        return self.now

    def advance(self, seconds: int) -> None:
        self.now += seconds


@pytest.fixture
def anyio_backend() -> str:
    return "asyncio"


@pytest.fixture
def data_dir(tmp_path: Path) -> Path:
    return tmp_path / "data"


@pytest.fixture
def make_settings(tmp_path: Path, data_dir: Path) -> Callable[..., Settings]:
    registry = tmp_path / "shops.dev.toml"
    registry.write_text(DEV_REGISTRY, encoding="utf-8")

    def factory(**overrides: Any) -> Settings:
        values: dict[str, Any] = {
            "data_dir": data_dir,
            "shop_registry_path": registry,
            "session_secret": "s" * 48,
            "demo_password": "demo-password",
            "flitt_card_mode": "simulated",
            "flitt_charge_mode": "simulated",
            "flitt_refund_mode": "simulated",
        }
        values.update(overrides)
        return Settings(_env_file=None, **values)

    return factory


@pytest.fixture
def settings(make_settings: Callable[..., Settings]) -> Settings:
    return make_settings()


@pytest.fixture
def clock() -> FixedClock:
    return FixedClock()


@pytest.fixture
async def make_app(settings: Settings, clock: FixedClock) -> AsyncIterator[Callable[..., Any]]:
    async with AsyncExitStack() as stack:

        async def factory(
            app_settings: Settings | None = None,
            transport: httpx2.AsyncBaseTransport | None = None,
        ) -> FastAPI:
            app = create_app(app_settings or settings, http_transport=transport)
            get_context(app).clock = clock
            await stack.enter_async_context(app.router.lifespan_context(app))
            return app

        yield factory


@pytest.fixture
async def app(make_app: Callable[..., Any]) -> FastAPI:
    return await make_app()


@pytest.fixture
def ctx(app: FastAPI) -> AppContext:
    return get_context(app)


@pytest.fixture
async def client(app: FastAPI) -> AsyncIterator[httpx2.AsyncClient]:
    transport = httpx2.ASGITransport(app=app, raise_app_exceptions=False)
    async with httpx2.AsyncClient(transport=transport, base_url="http://localhost:8090") as c:
        yield c
