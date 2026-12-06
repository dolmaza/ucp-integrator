"""The gateway: one process for the platform web UI, the MCP server and the merchant client."""

import contextlib

import httpx2
from fastapi import FastAPI
from fastapi.responses import JSONResponse

from gateway import db, web
from gateway.config import Settings
from gateway.firewall import Provenance
from gateway.mcp_server import USER_SCOPE_KEY, authenticate, build_mcp, mcp_asgi
from gateway.merchant import MerchantClient
from gateway.profile import build_profile
from gateway.shopping import ShoppingService
from gateway.signing import SigningKey
from gateway.vault import Vault


def create_app(settings: Settings, merchant_http: httpx2.AsyncClient | None = None):
    """Tests pass an in-process `merchant_http`; production builds a real one."""
    key = SigningKey.load_or_create(settings.signing_key_path)
    profile = build_profile(key.jwk())
    connection = db.connect(settings.data_dir)
    vault = Vault(connection, settings.encryption_key)
    merchant_http = merchant_http or httpx2.AsyncClient(timeout=20)
    merchant = MerchantClient(settings.merchant_url, settings.profile_url, key, merchant_http)
    service = ShoppingService(connection, vault, merchant, Provenance(connection), settings.public_base_url)
    mcp = build_mcp(service)
    mcp_app = mcp_asgi(mcp)

    @contextlib.asynccontextmanager
    async def lifespan(_app):
        async with mcp.session_manager.run():
            yield
        await merchant_http.aclose()

    app = FastAPI(title="UCP shopping gateway", docs_url=None, redoc_url=None, openapi_url=None, lifespan=lifespan)
    app.state.vault = vault
    app.state.service = service
    app.state.db = connection
    app.state.settings = settings
    app.include_router(web.build_router(app.state))
    app.add_exception_handler(web.LoginRequired, web.login_redirect)

    @app.get("/.well-known/ucp", include_in_schema=False)
    def agent_profile() -> JSONResponse:
        return JSONResponse(profile, headers={"Cache-Control": "public, max-age=300"})

    async def gateway(scope, receive, send):
        path = scope.get("path", "")
        if scope["type"] == "http" and (path == "/mcp" or path.startswith("/mcp/")):
            user_id = authenticate(scope, vault)
            if user_id is None:
                response = JSONResponse({"error": "invalid_connector_token"}, status_code=401)
                return await response(scope, receive, send)
            scope = dict(scope, path="/", raw_path=b"/", root_path="", state={**scope.get("state", {}), USER_SCOPE_KEY: user_id})
            return await mcp_app(scope, receive, send)
        return await app(scope, receive, send)

    gateway.state = app.state
    gateway.router = app.router
    return gateway
