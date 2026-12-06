"""Settings of the mock client, read from the environment [part 04, 9.3]."""

from pathlib import Path

from pydantic import AliasChoices, Field
from pydantic_settings import BaseSettings, SettingsConfigDict

SHOP_A = "mock-gateway-a.localhost"
SHOP_B = "mock-gateway-b.localhost"


class Settings(BaseSettings):
    """`MOCK_*` variables, plus `DEMO_USER` and `DEMO_PASSWORD` from the layer's `.env`."""

    model_config = SettingsConfigDict(env_prefix="MOCK_", extra="ignore")

    layer_url: str = "http://localhost:8090"
    # Development only: these keys open nothing but the stand-in shops of a local run
    # (D1 row 8). The layer's development registry holds their SHA-256.
    shop_key_a: str = "dev-shop-a-key-not-a-secret"
    shop_key_b: str = "dev-shop-b-key-not-a-secret"
    gateway_port: int = 8091
    # Inside compose the other containers reach the stand-in gateway by its aliases.
    gateway_bind: str = "0.0.0.0"  # noqa: S104 - the stand-in gateway must be reachable from the layer's container
    data_dir: Path = Path(".mock-client")
    demo_user: str = Field(
        default="demo", validation_alias=AliasChoices("MOCK_DEMO_USER", "DEMO_USER")
    )
    demo_password: str = Field(
        default="", validation_alias=AliasChoices("MOCK_DEMO_PASSWORD", "DEMO_PASSWORD")
    )
    poll_interval_seconds: float = 2.0
    hold_timeout_seconds: float = 60.0
    charge_timeout_seconds: float = 9.0

    def shop_key(self, shop_id: str) -> str:
        """The raw shop key of a stand-in shop; KeyError for another shop id."""
        return {SHOP_A: self.shop_key_a, SHOP_B: self.shop_key_b}[shop_id]
