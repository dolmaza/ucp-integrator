"""The shop registry and the gateway key cache (part 03, section 6; part 02, rows 8 and 9).

- `load_registry(path) -> Registry`: reads the `[[shop]]` entries of `SHOP_REGISTRY_PATH`.
  `Registry.by_id(id)` finds a shop by its AP2 merchant id; `Registry.by_shop_key(raw)`
  finds it by the SHA-256 of a presented shop key, comparing in constant time.
- `registry_problems(path) -> list[str]`: the start-up check lines; never a path or value.
- `GatewayKeys`: each gateway's UCP profile `keys[]`, fetched through the app's shared
  `httpx2` client (2 s connect, 3 s read) and cached for 60 s per shop.
  `GatewayKeys.verify_checkout(...)` verifies a checkout JWT under that set and refreshes
  the set once when the checkout's `kid` is unknown.
- `GatewayUnreachable(profile_url)`: the profile could not be fetched or used. The caller
  (T15b) converts it to 503 `gateway_unreachable`, naming `profile_url`.
- `shop_registry(ctx)`, `gateway_keys(ctx)`: the one registry and key cache of an app.
"""

import hashlib
import hmac
import re
import tomllib
from collections.abc import Callable, Mapping, Sequence
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any
from weakref import WeakKeyDictionary

import httpx2

from ap2_mandates import checkout_jwt
from ap2_mandates.errors import RULE_CHECKOUT_KID, Ap2Error
from flitt_ap2_layer.context import AppContext

KEY_CACHE_SECONDS = 60
PROFILE_TIMEOUT = httpx2.Timeout(3.0, connect=2.0)
SHOP_FIELDS = ("id", "name", "website", "gateway_url", "gateway_profile_url", "shop_key_sha256")

_HEX64 = re.compile(r"^[0-9a-fA-F]{64}$")
_HASH_FIX = (
    "shop_key_sha256 must be 64 hex characters; put the SHA-256 hex of that shop's key there "
    '(python -c "import hashlib,sys;print(hashlib.sha256(sys.argv[1].encode()).hexdigest())" '
    "<key>)"
)

type Jwk = Mapping[str, object]
type VerifyCheckout = Callable[[str, Sequence[Jwk]], dict[str, Any]]


class RegistryError(ValueError):
    """The registry file is missing or wrong; `problems` are the start-up lines."""

    def __init__(self, problems: list[str]) -> None:
        super().__init__("; ".join(problems))
        self.problems = problems


class GatewayUnreachable(Exception):
    """A gateway's UCP profile could not be fetched, or held no usable `keys[]`.

    The message names the profile address only, never a response body.
    """

    def __init__(self, profile_url: str) -> None:
        super().__init__(f"gateway profile cannot be fetched: {profile_url}")
        self.profile_url = profile_url


@dataclass(frozen=True, slots=True)
class Shop:
    id: str
    name: str
    website: str
    gateway_url: str
    gateway_profile_url: str
    shop_key_sha256: str  # lower-case hex


@dataclass(frozen=True, slots=True)
class Registry:
    shops: tuple[Shop, ...]

    def by_id(self, shop_id: str) -> Shop | None:
        """The shop whose AP2 merchant id is `shop_id` (row 8: `payee.id`)."""
        return next((shop for shop in self.shops if shop.id == shop_id), None)

    def by_shop_key(self, raw_key: str) -> Shop | None:
        """The shop whose `shop_key_sha256` is the SHA-256 of `raw_key`.

        Every entry is compared with `hmac.compare_digest`, with no early exit, so the
        time taken does not tell which entry, or how much of a hash, matched.
        """
        digest = hashlib.sha256(raw_key.encode("utf-8")).hexdigest()
        found = None
        for shop in self.shops:
            if hmac.compare_digest(digest, shop.shop_key_sha256):
                found = shop
        return found


def _entry_problems(index: int, entry: object) -> tuple[Shop | None, str | None]:
    """One entry: the shop, or one line naming every problem of the entry."""
    prefix = f"SHOP_REGISTRY_PATH file, shop entry {index}: "
    if not isinstance(entry, dict):
        return None, prefix + "must be a table ([[shop]])"
    faults = []
    digest = entry.get("shop_key_sha256")
    if not isinstance(digest, str) or not _HEX64.fullmatch(digest):
        faults.append(_HASH_FIX)
    missing = [
        name
        for name in SHOP_FIELDS[:-1]
        if not isinstance(entry.get(name), str) or not entry[name].strip()
    ]
    if missing:
        faults.append(f"{', '.join(missing)} must be non-empty strings; add them")
    if faults:
        return None, prefix + "; ".join(faults)
    values = {name: entry[name] for name in SHOP_FIELDS}
    values["shop_key_sha256"] = values["shop_key_sha256"].lower()
    return Shop(**values), None


def load_registry(path: Path) -> Registry:
    """Read and check the registry file. Raises `RegistryError` with one line per problem;
    no line holds the path or a value from the file."""
    if not path.is_file():
        raise RegistryError(
            [
                "SHOP_REGISTRY_PATH names no file; it must point at a shops TOML file; set it "
                "to the path of config/shops.dev.toml or config/shops.toml"
            ]
        )
    try:
        data = tomllib.loads(path.read_text(encoding="utf-8"))
    except (OSError, UnicodeDecodeError, tomllib.TOMLDecodeError):
        raise RegistryError(
            [
                "SHOP_REGISTRY_PATH file is not valid TOML; it must hold [[shop]] entries; "
                "correct the file"
            ]
        ) from None
    entries = data.get("shop", [])
    if not isinstance(entries, list):
        raise RegistryError(
            ["SHOP_REGISTRY_PATH file: `shop` must be an array of tables ([[shop]])"]
        )
    problems: list[str] = []
    shops: list[Shop] = []
    for index, entry in enumerate(entries, start=1):
        shop, problem = _entry_problems(index, entry)
        if problem is not None:
            problems.append(problem)
        elif shop is not None:
            shops.append(shop)
    ids = [shop.id for shop in shops]
    hashes = [shop.shop_key_sha256 for shop in shops]
    if len(set(ids)) != len(ids):
        problems.append(
            "SHOP_REGISTRY_PATH file: two shop entries have the same id; make it unique"
        )
    if len(set(hashes)) != len(hashes):
        problems.append(
            "SHOP_REGISTRY_PATH file: two shop entries have the same shop_key_sha256; give each "
            "shop its own key"
        )
    if problems:
        raise RegistryError(problems)
    return Registry(tuple(shops))


def registry_problems(path: Path) -> list[str]:
    """The start-up check of the registry file: no lines when it loads."""
    try:
        load_registry(path)
    except RegistryError as exc:
        return exc.problems
    return []


@dataclass(slots=True)
class _Cached:
    fetched_at: int
    keys: list[Jwk]


@dataclass
class GatewayKeys:
    """Each gateway's profile `keys[]`, cached `ttl` seconds per shop id."""

    ttl: int = KEY_CACHE_SECONDS
    _cache: dict[str, _Cached] = field(default_factory=dict)

    async def _fetch(self, http: httpx2.AsyncClient, shop: Shop) -> list[Jwk]:
        url = shop.gateway_profile_url
        try:
            response = await http.get(url, timeout=PROFILE_TIMEOUT)
            response.raise_for_status()
            profile = response.json()
        except (httpx2.HTTPError, httpx2.InvalidURL, ValueError):
            raise GatewayUnreachable(url) from None
        keys = profile.get("keys") if isinstance(profile, dict) else None
        if not isinstance(keys, list):
            raise GatewayUnreachable(url)
        return [key for key in keys if isinstance(key, dict)]

    async def keys(
        self, http: httpx2.AsyncClient, shop: Shop, now: int, *, refresh: bool = False
    ) -> tuple[list[Jwk], bool]:
        """The shop's gateway keys and whether they were fetched by this call.

        A cached set younger than `ttl` seconds is used unless `refresh`. Raises
        `GatewayUnreachable`; a failed fetch leaves the cache as it was.
        """
        cached = self._cache.get(shop.id)
        if not refresh and cached is not None and now - cached.fetched_at < self.ttl:
            return cached.keys, False
        keys = await self._fetch(http, shop)
        self._cache[shop.id] = _Cached(now, keys)
        return keys, True

    async def verify_checkout(
        self,
        http: httpx2.AsyncClient,
        shop: Shop,
        jwt: str,
        now: int,
        *,
        verify: VerifyCheckout | None = None,
    ) -> dict[str, Any]:
        """Verify `jwt` under the shop's gateway keys and return the checkout (row 9).

        When `verify` refuses with rule `checkout.kid` and the keys came from the cache,
        the set is fetched once more and `verify` runs once more. Raises the `Ap2Error`
        of `verify` (`merchant_authorization_invalid`) or `GatewayUnreachable`.
        """
        check = verify or checkout_jwt.verify_checkout_jwt
        keys, fresh = await self.keys(http, shop, now)
        try:
            return check(jwt, keys)
        except Ap2Error as exc:
            if exc.rule != RULE_CHECKOUT_KID or fresh:
                raise
        keys, _ = await self.keys(http, shop, now, refresh=True)
        return check(jwt, keys)


@dataclass(slots=True)
class _AppState:
    registry: Registry
    gateway_keys: GatewayKeys


# One state per app, keyed by the app's shared HTTP client (AppContext is not hashable).
# The value holds no reference to the client, so the entry goes with the app.
_STATES: WeakKeyDictionary[httpx2.AsyncClient, _AppState] = WeakKeyDictionary()


def _state(ctx: AppContext) -> _AppState:
    state = _STATES.get(ctx.http)
    if state is None:
        state = _AppState(load_registry(ctx.settings.shop_registry_path), GatewayKeys())
        _STATES[ctx.http] = state
    return state


def shop_registry(ctx: AppContext) -> Registry:
    """The app's registry, read from `SHOP_REGISTRY_PATH` on first use."""
    return _state(ctx).registry


def gateway_keys(ctx: AppContext) -> GatewayKeys:
    """The app's gateway key cache."""
    return _state(ctx).gateway_keys


async def verify_checkout(ctx: AppContext, shop: Shop, jwt: str) -> dict[str, Any]:
    """Row 9 for a route: `gateway_keys(ctx).verify_checkout` with the app's client and
    clock."""
    return await gateway_keys(ctx).verify_checkout(ctx.http, shop, jwt, ctx.clock())
