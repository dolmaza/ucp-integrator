import base64
import contextlib
import json
import os
from dataclasses import dataclass
from pathlib import Path

import httpx2
import pytest
from mcp import Client
from mcp.client.extension import advertise
from mcp.client.streamable_http import streamable_http_client

from fake_merchant import FakeMerchant
from gateway import payments
from gateway.app import create_app
from gateway.config import Settings

PUBLIC = "https://gateway.test"
MERCHANT = "https://shop.test"
APPS = advertise("io.modelcontextprotocol/ui", {"mimeTypes": ["text/html;profile=mcp-app"]})
TOKENS_META = "gateway/accept_tokens"

# Every personal value any test shopper has. No tool result or event may ever contain one.
PERSONAL_DATA: set[str] = set()


@pytest.fixture
def anyio_backend():
    return "asyncio"


def make_settings(tmp_path: Path) -> Settings:
    return Settings(
        public_base_url=PUBLIC,
        merchant_url=MERCHANT,
        data_dir=tmp_path / "data",
        signing_key_path=tmp_path / "keys" / "agent.pem",
        encryption_key=base64.urlsafe_b64encode(os.urandom(32)).decode(),
    )


class Tools:
    def __init__(self, client: Client):
        self.client = client

    async def raw(self, name: str, **arguments):
        result = await self.client.call_tool(name, arguments)
        wire = json.dumps(result.model_dump(by_alias=True, mode="json"), ensure_ascii=False)
        leaked = [value for value in PERSONAL_DATA if value in wire]
        assert not leaked, f"{name} leaked personal data: {leaked}"
        return result

    async def call(self, name: str, **arguments) -> dict:
        return json.loads((await self.raw(name, **arguments)).content[0].text)

    async def offer(self, name: str, **arguments) -> tuple[dict, dict[int, str]]:
        """A tool result and the accept tokens the card would receive in `_meta`."""
        result = await self.raw(name, **arguments)
        tokens = (result.meta or {}).get(TOKENS_META, {})
        return json.loads(result.content[0].text), {int(k): v for k, v in tokens.items()}


@dataclass
class Harness:
    app: object
    merchant: FakeMerchant
    settings: Settings

    def http(self) -> httpx2.AsyncClient:
        return httpx2.AsyncClient(transport=httpx2.ASGITransport(app=self.app), base_url=PUBLIC)

    @contextlib.asynccontextmanager
    async def mcp(self, token: str, apps: bool = True):
        async with self.http() as http, Client(
            streamable_http_client(f"{PUBLIC}/mcp/{token}", http_client=http), extensions=[APPS] if apps else None
        ) as client:
            yield Tools(client)

    def checkout_payloads(self) -> list[dict]:
        return [json.loads(r["body"]) for r in self.merchant.requests if r["path"].startswith("/ucp/v1/checkout-sessions") and r["body"]]

    def checkouts(self) -> dict[str, str]:
        """Every checkout at the merchant: id → status."""
        return {cid: c["status"] for cid, c in self.merchant.checkouts.items()}


@pytest.fixture
async def harness(tmp_path):
    settings = make_settings(tmp_path)
    merchant = FakeMerchant()
    app = create_app(settings, merchant_http=httpx2.AsyncClient(transport=httpx2.ASGITransport(app=merchant.app), base_url=MERCHANT))
    merchant.profile_http = httpx2.AsyncClient(transport=httpx2.ASGITransport(app=app), base_url=PUBLIC)
    merchant.approve(settings.profile_url)
    async with app.router.lifespan_context(app):
        yield Harness(app, merchant, settings)


CARDS = {"ok": "4111111111111111", "declines": "4000000000000002"}
HOME = {
    "first_name": "ნინო", "last_name": "ბერიძე", "phone_number": "+995599123456",
    "street_address": "ჭავჭავაძის გამზირი 37", "address_locality": "თბილისი", "address_country": "GE", "postal_code": "0179",
}
OFFICE = {
    "first_name": "ნინო", "last_name": "ბერიძე", "phone_number": "+995599123456",
    "street_address": "რუსთაველის გამზირი 12", "address_locality": "თბილისი", "address_country": "GE", "postal_code": "0108",
}


@dataclass
class Shopper:
    user_id: str
    token: str
    email: str
    password: str


def add_shopper(harness: Harness, email: str = "nino.beridze@example.ge") -> Shopper:
    vault = harness.app.state.vault
    password = "correct horse battery"
    user_id = vault.create_user(email, password)
    vault.add_address(user_id, "home", HOME, default=True)
    vault.add_address(user_id, "office", OFFICE)
    for label, number in CARDS.items():
        token, brand, last4 = payments.tokenize(number, "12/30", "123")
        vault.add_card(user_id, label, brand, last4, token, default=label == "ok")
    PERSONAL_DATA.update(vault.personal_values(user_id))
    return Shopper(user_id, vault.issue_connector_token(user_id), email, password)


@pytest.fixture
def shopper(harness) -> Shopper:
    return add_shopper(harness)


async def offer(tools: Tools, options: list[tuple[str, int]], query: str = "ფეხსაცმელი", **labels) -> tuple[dict, dict[int, str]]:
    """Search, then propose (item_id, quantity) options. Returns the offer and its accept tokens."""
    await tools.call("search_products", query=query)
    return await tools.offer("propose_options", options=[{"item_id": i, "quantity": q, "why": "ზომა 42, შავი, ტექსტილი"} for i, q in options],
                             **labels)
