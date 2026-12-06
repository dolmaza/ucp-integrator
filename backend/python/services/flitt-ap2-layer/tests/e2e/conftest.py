"""Fixtures for the in-process end-to-end tests: the real layer app and the real mock client.

- `gateway_app`: the mock client's stand-in gateway (both shops, picked by `Host`).
- `layer_app`: the real layer (`create_app`), Flitt in simulated mode, the committed
  development registry (`config/shops.dev.toml`, both shops), the real clock. Its HTTP
  client reaches the stand-in gateway's two host names through `GatewayRouter`; any other
  host is a connection error, so nothing leaves the process.
- `mock_settings`: the mock client's settings: the layer's demo password, short waits.
- `layer_client`, `gateway_client`: the mock client's two clients, bound to the two apps.
  The person's session cookie stays in `layer_client` after a scenario.
- `world`: a mock-client `World` with `--auto-approve`, for tests that compose the
  scenario's helpers.
- `scenario(name)`: runs `run_scenario(name, ..., auto_approve=True)`; returns
  `(exit status, printed output)`.
- `exchanges`: every request `layer_client` sent and the answer it got (`Exchange`), in
  order; used to compare CONTRACTS.md with the real answers and to look for secrets.
- `flitt_transport`: None, so Flitt is simulated. A module that sets the Flitt modes to
  `real` overrides it with `FakeFlitt(...).transport`, which `GatewayRouter` reaches for
  Flitt's host.
"""

import io
import sys
from collections.abc import AsyncIterator, Awaitable, Callable
from pathlib import Path

import httpx2
import pytest
from fastapi import FastAPI
from starlette.applications import Starlette

from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.main import create_app
from flitt_ap2_layer.settings import Settings as LayerSettings
from mock_client.gateway import create_gateway_app
from mock_client.scenarios import World, build_world, run_scenario
from mock_client.settings import SHOP_A, SHOP_B
from mock_client.settings import Settings as MockSettings

sys.path.insert(0, str(Path(__file__).parent))
from e2e_support import DEMO_PASSWORD, DEV_REGISTRY, FLITT_HOST, Exchange, Recording  # noqa: E402

LAYER_URL = "http://localhost:8090"


class GatewayRouter(httpx2.AsyncBaseTransport):
    """The layer's outgoing transport: the stand-in gateway's host names go to its ASGI
    app (the `Host` header is kept, so it picks the shop); Flitt's host goes to `flitt`
    when given; any other host is refused."""

    def __init__(self, gateway: Starlette, flitt: httpx2.AsyncBaseTransport | None = None) -> None:
        self._gateway = httpx2.ASGITransport(app=gateway)
        self._flitt = flitt

    async def handle_async_request(self, request: httpx2.Request) -> httpx2.Response:
        if request.url.host in {SHOP_A, SHOP_B}:
            return await self._gateway.handle_async_request(request)
        if self._flitt is not None and request.url.host == FLITT_HOST:
            return await self._flitt.handle_async_request(request)
        raise httpx2.ConnectError(
            f"no route to {request.url.host} in the e2e test", request=request
        )


@pytest.fixture
def flitt_transport() -> httpx2.AsyncBaseTransport | None:
    return None


@pytest.fixture
def exchanges() -> list[Exchange]:
    return []


@pytest.fixture
def gateway_app(tmp_path: Path) -> Starlette:
    return create_gateway_app(tmp_path / "mock-client")


@pytest.fixture
def layer_settings(make_settings: Callable[..., LayerSettings]) -> LayerSettings:
    return make_settings(shop_registry_path=DEV_REGISTRY, demo_password=DEMO_PASSWORD)


@pytest.fixture
async def layer_app(
    layer_settings: LayerSettings,
    gateway_app: Starlette,
    flitt_transport: httpx2.AsyncBaseTransport | None,
) -> AsyncIterator[FastAPI]:
    app = create_app(layer_settings, http_transport=GatewayRouter(gateway_app, flitt_transport))
    async with app.router.lifespan_context(app):
        yield app


@pytest.fixture
def layer_ctx(layer_app: FastAPI) -> AppContext:
    return get_context(layer_app)


@pytest.fixture
def mock_settings(tmp_path: Path) -> MockSettings:
    return MockSettings(
        data_dir=tmp_path / "mock-client",
        layer_url=LAYER_URL,
        demo_password=DEMO_PASSWORD,
        poll_interval_seconds=0.05,
        hold_timeout_seconds=5,
    )


@pytest.fixture
async def layer_client(
    layer_app: FastAPI, exchanges: list[Exchange]
) -> AsyncIterator[httpx2.AsyncClient]:
    asgi = httpx2.ASGITransport(app=layer_app, raise_app_exceptions=False)
    transport = Recording(asgi, exchanges)
    async with httpx2.AsyncClient(transport=transport, base_url=LAYER_URL) as client:
        yield client


@pytest.fixture
async def gateway_client(gateway_app: Starlette) -> AsyncIterator[httpx2.AsyncClient]:
    async with httpx2.AsyncClient(transport=httpx2.ASGITransport(app=gateway_app)) as client:
        yield client


@pytest.fixture
def world(
    layer_client: httpx2.AsyncClient,
    gateway_client: httpx2.AsyncClient,
    mock_settings: MockSettings,
) -> tuple[World, io.StringIO]:
    out = io.StringIO()
    w = build_world(
        layer_client=layer_client,
        gateway_client=gateway_client,
        settings=mock_settings,
        out=out,
        auto_approve=True,
    )
    return w, out


@pytest.fixture
def scenario(
    layer_client: httpx2.AsyncClient,
    gateway_client: httpx2.AsyncClient,
    mock_settings: MockSettings,
) -> Callable[[str], Awaitable[tuple[int, str]]]:
    async def run(name: str) -> tuple[int, str]:
        out = io.StringIO()
        code = await run_scenario(
            name,
            layer_client=layer_client,
            gateway_client=gateway_client,
            settings=mock_settings,
            out=out,
            auto_approve=True,
        )
        print(out.getvalue(), end="")  # shown with `pytest -s` (the hello-world run)
        return code, out.getvalue()

    return run
