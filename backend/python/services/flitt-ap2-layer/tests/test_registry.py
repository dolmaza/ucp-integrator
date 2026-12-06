"""Shop registry and gateway key cache (T12)."""

import hashlib
from collections.abc import Callable, Mapping, Sequence
from pathlib import Path
from typing import Any

import httpx2
import pytest

from ap2_mandates import httpsig, keys
from ap2_mandates.checkout_jwt import attach, checkout_hash, sign_merchant_authorization
from ap2_mandates.constraints import Payee, PaymentAmount, PaymentInstrument
from ap2_mandates.errors import (
    MERCHANT_AUTHORIZATION_INVALID,
    RULE_CHECKOUT_KID,
    RULE_CHECKOUT_SIGNATURE,
    Ap2Error,
)
from ap2_mandates.mandates import close_payment
from flitt_ap2_layer.context import AppContext, get_context
from flitt_ap2_layer.registry import (
    KEY_CACHE_SECONDS,
    GatewayKeys,
    GatewayUnreachable,
    RegistryError,
    Shop,
    gateway_keys,
    load_registry,
    shop_registry,
)
from flitt_ap2_layer.services import cards, limits
from flitt_ap2_layer.settings import Settings
from flitt_ap2_layer.startup import run_checks

pytestmark = pytest.mark.anyio

KEY_A = "dev-shop-a-key-not-a-secret"
KEY_B = "dev-shop-b-key-not-a-secret"
HASH_A = "c4def98bbf291102c40130938a9bc5a9a94515502f8e3efa2fa7270a6c532093"
HASH_B = "6392095cead4f454457241de94b83ecceaefd036f10e56f6d1084bce4cc1bec3"
PROFILE_A = "http://mock-gateway-a.localhost:8091/.well-known/ucp"
NOW = 1_796_552_100


def _entry(shop_id: str, digest: str) -> str:
    base = f"http://{shop_id}:8091"
    return (
        f'[[shop]]\nid = "{shop_id}"\nname = "Shop {shop_id}"\nwebsite = "{base}"\n'
        f'gateway_url = "{base}"\ngateway_profile_url = "{base}/.well-known/ucp"\n'
        f'shop_key_sha256 = "{digest}"\n'
    )


TWO_SHOPS = _entry("mock-gateway-a.localhost", HASH_A) + _entry(
    "mock-gateway-b.localhost", HASH_B.upper()
)

SHOP_A = Shop(
    id="mock-gateway-a.localhost",
    name="Shop A",
    website="http://mock-gateway-a.localhost:8091",
    gateway_url="http://mock-gateway-a.localhost:8091",
    gateway_profile_url=PROFILE_A,
    shop_key_sha256=HASH_A,
)


@pytest.fixture
def write_registry(tmp_path: Path) -> Callable[[str], Path]:
    def write(text: str) -> Path:
        path = tmp_path / "shops-under-test.toml"
        path.write_text(text, encoding="utf-8")
        return path

    return write


# --- registry file ------------------------------------------------------------------


def test_load_and_find_by_id(write_registry: Callable[[str], Path]) -> None:
    registry = load_registry(write_registry(TWO_SHOPS))
    assert [shop.id for shop in registry.shops] == [
        "mock-gateway-a.localhost",
        "mock-gateway-b.localhost",
    ]
    shop = registry.by_id("mock-gateway-b.localhost")
    assert shop is not None and shop.gateway_profile_url.endswith("/.well-known/ucp")
    assert registry.by_id("mock-gateway-c.localhost") is None


def test_find_by_shop_key(write_registry: Callable[[str], Path]) -> None:
    registry = load_registry(write_registry(TWO_SHOPS))
    assert hashlib.sha256(KEY_A.encode()).hexdigest() == HASH_A
    shop_a, shop_b = registry.by_shop_key(KEY_A), registry.by_shop_key(KEY_B)
    assert shop_a is not None and shop_a.id == "mock-gateway-a.localhost"
    # An upper-case hash in the file still matches.
    assert shop_b is not None and shop_b.id == "mock-gateway-b.localhost"


@pytest.mark.parametrize("presented", ["", "dev-shop-a-key-not-a-secreT", HASH_A, "x" * 100])
def test_wrong_shop_key_is_refused(write_registry: Callable[[str], Path], presented: str) -> None:
    assert load_registry(write_registry(TWO_SHOPS)).by_shop_key(presented) is None


def test_missing_file_line(make_settings: Callable[..., Settings], tmp_path: Path) -> None:
    missing = tmp_path / "secret-dir" / "shops.toml"
    lines = run_checks(make_settings(shop_registry_path=missing))
    assert len(lines) == 1
    assert lines[0].startswith("SHOP_REGISTRY_PATH names no file")
    assert "secret-dir" not in lines[0]


@pytest.mark.parametrize("digest", ["<64 hex chars>", "ab" * 31, "g" * 64, HASH_A + "0"])
def test_bad_hash_line(
    make_settings: Callable[..., Settings],
    write_registry: Callable[[str], Path],
    digest: str,
) -> None:
    lines = run_checks(make_settings(shop_registry_path=write_registry(_entry("s.x", digest))))
    assert len(lines) == 1
    assert lines[0].startswith("SHOP_REGISTRY_PATH file, shop entry 1: shop_key_sha256 must")
    assert digest not in lines[0]


def test_missing_fields_and_duplicates(write_registry: Callable[[str], Path]) -> None:
    text = '[[shop]]\nid = "a"\nshop_key_sha256 = "' + HASH_A + '"\n'
    with pytest.raises(RegistryError) as missing:
        load_registry(write_registry(text))
    assert missing.value.problems == [
        "SHOP_REGISTRY_PATH file, shop entry 1: name, website, gateway_url, "
        "gateway_profile_url must be non-empty strings; add them"
    ]
    twice = _entry("a.x", HASH_A) + _entry("a.x", HASH_A)
    with pytest.raises(RegistryError) as duplicate:
        load_registry(write_registry(twice))
    assert len(duplicate.value.problems) == 2


def test_bad_toml_line(write_registry: Callable[[str], Path]) -> None:
    with pytest.raises(RegistryError) as bad:
        load_registry(write_registry("[[shop]\nid="))
    assert bad.value.problems[0].startswith("SHOP_REGISTRY_PATH file is not valid TOML")


# --- gateway key cache --------------------------------------------------------------


class Gateway:
    """A fake gateway profile: counts fetches, serves `keys`, or fails as told."""

    def __init__(self, kids: list[str]) -> None:
        self.kids = kids
        self.fetches = 0
        self.timeouts: list[dict[str, Any]] = []
        self.fail: Exception | None = None
        self.body: bytes | None = None
        self.status = 200

    def handler(self, request: httpx2.Request) -> httpx2.Response:
        self.fetches += 1
        self.timeouts.append(request.extensions.get("timeout", {}))
        assert str(request.url) == PROFILE_A
        if self.fail is not None:
            raise self.fail
        if self.body is not None:
            return httpx2.Response(self.status, content=self.body)
        keys = [{"kty": "EC", "crv": "P-256", "kid": kid} for kid in self.kids]
        return httpx2.Response(self.status, json={"ucp": {"version": "x"}, "keys": keys})


def fake_verify(jwt: str, keys: Sequence[Mapping[str, object]]) -> dict[str, Any]:
    """Stands in for `verify_checkout_jwt`: the 'JWT' is the kid it was signed with."""
    if not any(key.get("kid") == jwt for key in keys):
        raise Ap2Error(MERCHANT_AUTHORIZATION_INVALID, RULE_CHECKOUT_KID)
    if jwt == "bad-signature":
        raise Ap2Error(MERCHANT_AUTHORIZATION_INVALID, RULE_CHECKOUT_SIGNATURE)
    return {"kid": jwt}


@pytest.fixture
def gateway() -> Gateway:
    return Gateway(["k1"])


@pytest.fixture
async def http(gateway: Gateway) -> Any:
    async with httpx2.AsyncClient(transport=httpx2.MockTransport(gateway.handler)) as client:
        yield client


async def test_fetch_uses_profile_timeouts(gateway: Gateway, http: httpx2.AsyncClient) -> None:
    keys, fresh = await GatewayKeys().keys(http, SHOP_A, NOW)
    assert fresh and [key["kid"] for key in keys] == ["k1"]
    assert gateway.timeouts[0]["connect"] == 2.0 and gateway.timeouts[0]["read"] == 3.0


async def test_cache_hit_and_expiry(gateway: Gateway, http: httpx2.AsyncClient) -> None:
    cache = GatewayKeys()
    await cache.keys(http, SHOP_A, NOW)
    _, fresh = await cache.keys(http, SHOP_A, NOW + KEY_CACHE_SECONDS - 1)
    assert not fresh and gateway.fetches == 1
    gateway.kids = ["k2"]
    keys, fresh = await cache.keys(http, SHOP_A, NOW + KEY_CACHE_SECONDS)
    assert fresh and gateway.fetches == 2 and keys[0]["kid"] == "k2"


async def test_unknown_kid_refreshes_exactly_once(
    gateway: Gateway, http: httpx2.AsyncClient
) -> None:
    cache = GatewayKeys()
    result = await cache.verify_checkout(http, SHOP_A, "k1", NOW, verify=fake_verify)
    assert result == {"kid": "k1"}
    assert gateway.fetches == 1
    # The gateway rotated its key: the cached set lacks it, one refresh finds it.
    gateway.kids = ["k2"]
    result = await cache.verify_checkout(http, SHOP_A, "k2", NOW + 1, verify=fake_verify)
    assert result == {"kid": "k2"} and gateway.fetches == 2
    # Still unknown after the refresh: refused, and no second refresh.
    with pytest.raises(Ap2Error) as refused:
        await cache.verify_checkout(http, SHOP_A, "k9", NOW + 2, verify=fake_verify)
    assert refused.value.rule == RULE_CHECKOUT_KID and gateway.fetches == 3


async def test_no_refresh_when_the_set_was_just_fetched(
    gateway: Gateway, http: httpx2.AsyncClient
) -> None:
    with pytest.raises(Ap2Error):
        await GatewayKeys().verify_checkout(http, SHOP_A, "k9", NOW, verify=fake_verify)
    assert gateway.fetches == 1


async def test_other_refusals_do_not_refresh(gateway: Gateway, http: httpx2.AsyncClient) -> None:
    gateway.kids = ["bad-signature"]
    cache = GatewayKeys()
    await cache.keys(http, SHOP_A, NOW)
    with pytest.raises(Ap2Error) as refused:
        await cache.verify_checkout(http, SHOP_A, "bad-signature", NOW, verify=fake_verify)
    assert refused.value.rule == RULE_CHECKOUT_SIGNATURE and gateway.fetches == 1


@pytest.mark.parametrize(
    "fail",
    [
        httpx2.ConnectTimeout("connect"),
        httpx2.ReadTimeout("read"),
        httpx2.ConnectError("refused"),
    ],
)
async def test_transport_failure_is_unreachable(
    gateway: Gateway, http: httpx2.AsyncClient, fail: Exception
) -> None:
    gateway.fail = fail
    with pytest.raises(GatewayUnreachable) as unreachable:
        await GatewayKeys().keys(http, SHOP_A, NOW)
    assert unreachable.value.profile_url == PROFILE_A
    assert str(unreachable.value) == f"gateway profile cannot be fetched: {PROFILE_A}"


@pytest.mark.parametrize(
    ("status", "body"),
    [
        (200, b"<html>not json"),
        (200, b'["keys"]'),
        (200, b'{"keys": {"kid": "k1"}}'),
        (200, b'{"ucp": {}}'),
        (500, b'{"keys": []}'),
    ],
)
async def test_bad_answer_is_unreachable(
    gateway: Gateway, http: httpx2.AsyncClient, status: int, body: bytes
) -> None:
    gateway.status, gateway.body = status, body
    with pytest.raises(GatewayUnreachable) as unreachable:
        await GatewayKeys().keys(http, SHOP_A, NOW)
    assert str(unreachable.value).endswith(PROFILE_A)
    assert "not json" not in str(unreachable.value)


async def test_failed_refresh_keeps_the_cache(gateway: Gateway, http: httpx2.AsyncClient) -> None:
    cache = GatewayKeys()
    await cache.keys(http, SHOP_A, NOW)
    gateway.fail = httpx2.ReadTimeout("read")
    with pytest.raises(GatewayUnreachable):
        await cache.verify_checkout(http, SHOP_A, "k9", NOW + 1, verify=fake_verify)
    gateway.fail = None
    assert await cache.verify_checkout(http, SHOP_A, "k1", NOW + 2, verify=fake_verify)
    assert gateway.fetches == 2


async def test_app_state_is_one_per_app(ctx: AppContext) -> None:
    registry = shop_registry(ctx)
    assert registry is shop_registry(ctx) and gateway_keys(ctx) is gateway_keys(ctx)
    shop = registry.by_id("mock-gateway-a.localhost")
    assert shop is not None and registry.by_shop_key(KEY_A) == shop


# --- second shop (T25) --------------------------------------------------------------

CONFIG = Path(__file__).resolve().parents[1] / "config"


def _committed_registry(name: str, tmp_path: Path) -> Path:
    """A committed registry file; the example file's placeholder hashes are filled with
    the development hashes of shops A and B, in order (the service refuses to start with
    a placeholder)."""
    text = (CONFIG / name).read_text(encoding="utf-8")
    for digest in (HASH_A, HASH_B):
        text = text.replace('"<64 hex chars>"', f'"{digest}"', 1)
    path = tmp_path / name
    path.write_text(text, encoding="utf-8")
    return path


@pytest.mark.parametrize("name", ["shops.toml", "shops.dev.toml"])
async def test_both_shops_are_listed_and_a_payee_b_token_is_charged_only_by_shop_b(
    name: str,
    tmp_path: Path,
    make_settings: Callable[..., Settings],
    make_app: Callable[..., Any],
) -> None:
    """Both entries of each committed registry file are listed by `GET /agent/v1/shops`;
    a payment mandate whose payee is shop B gives a token that shop A's key cannot charge
    and shop B's key can."""
    path = _committed_registry(name, tmp_path)
    shops = load_registry(path).shops
    assert len(shops) == 2
    shop_a, shop_b = shops
    gateway_keys_by_host = {
        httpx2.URL(shop.gateway_profile_url).host: keys.generate_es256() for shop in shops
    }

    def profile(request: httpx2.Request) -> httpx2.Response:
        key = gateway_keys_by_host[request.url.host]
        return httpx2.Response(200, json={"keys": [keys.public_jwk(key, with_kid=True)]})

    app = await make_app(make_settings(shop_registry_path=path), httpx2.MockTransport(profile))
    ctx = get_context(app)
    agent_key = keys.generate_es256()
    transport = httpx2.ASGITransport(app=app, raise_app_exceptions=False)
    base = "http://localhost:8090"
    async with (
        httpx2.AsyncClient(transport=transport, base_url=base) as plain,
        httpx2.AsyncClient(
            transport=transport, base_url=base, auth=httpsig.SignAuth(agent_key, include_alg=False)
        ) as agent,
    ):
        listed = await plain.get("/agent/v1/shops")
        assert listed.status_code == 200
        assert [s["id"] for s in listed.json()["shops"]] == [shop_a.id, shop_b.id]
        assert [s["name"] for s in listed.json()["shops"]] == ["Shop A", "Shop B"]

        # Limits for both shops, confirmed with a saved card.
        body = {
            "agent_jwk": keys.public_jwk(agent_key),
            "kind": "general",
            "currency": "GEL",
            "amount_max": 10000,
            "shop_ids": [shop_a.id, shop_b.id],
        }
        proposed = await agent.post(
            "/agent/v1/limits/proposals", json=body, headers={"Idempotency-Key": "p-1"}
        )
        assert proposed.status_code == 201, proposed.text
        proposal_id = proposed.json()["proposal_id"]
        await cards.start_save(ctx)
        assert await limits.confirm(ctx, proposal_id) == "confirmed"
        conf = (await agent.get(f"/agent/v1/limits/proposals/{proposal_id}")).json()

        # A purchase at shop B: payee B, checkout signed by shop B's gateway.
        checkout = {
            "id": "chk_b1",
            "currency": "GEL",
            "line_items": [{"id": "li_1", "quantity": 1, "item": {"id": "x", "price": 2500}}],
            "totals": [{"type": "total", "amount": 2500}],
        }
        gateway_b = gateway_keys_by_host[httpx2.URL(shop_b.gateway_profile_url).host]
        jwt = attach(checkout, sign_merchant_authorization(checkout, gateway_b))
        chain = close_payment(
            conf["mandates"]["payment"],
            agent_key=agent_key,
            transaction_id=checkout_hash(jwt),
            payee=Payee(id=shop_b.id, name=shop_b.name, website=shop_b.website),
            payment_amount=PaymentAmount(amount=2500, currency="GEL"),
            payment_instrument=PaymentInstrument(id=conf["instrument"]["id"], type="card"),
            aud=conf["issuer"],
            now=NOW,
        )
        requested = await agent.post(
            "/agent/v1/payment-requests",
            json={"payment_mandate": chain, "checkout_jwt": jwt},
            headers={"Idempotency-Key": "r-1"},
        )
        assert requested.status_code == 201, requested.text
        charge = {
            "token": requested.json()["token"],
            "checkout_hash": checkout_hash(jwt),
            "amount": 2500,
            "currency": "GEL",
            "shop_order_ref": "order-b-1",
        }

        by_a = await plain.post(
            "/shop/v1/charges", headers={"Authorization": f"Bearer {KEY_A}"}, json=charge
        )
        assert by_a.status_code == 403
        assert by_a.json()["error"]["code"] == "token_wrong_shop"
        by_b = await plain.post(
            "/shop/v1/charges", headers={"Authorization": f"Bearer {KEY_B}"}, json=charge
        )
        assert by_b.status_code == 200, by_b.text
        assert by_b.json()["status"] == "charged"
