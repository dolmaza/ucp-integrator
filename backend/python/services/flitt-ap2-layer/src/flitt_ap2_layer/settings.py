"""Every setting of the service (part 01, section H), read from the environment.

Secrets are `SecretStr`, so they never show in a repr, a log line or a validation error.
`hide_input_in_errors=True` keeps every other value out of validation errors too.
"""

from pathlib import Path
from typing import Literal, Self

from pydantic import SecretStr, model_validator
from pydantic_settings import BaseSettings, SettingsConfigDict

type Mode = Literal["real", "simulated"]

DATABASE_FILE = "ap2-layer.db"
SESSION_SECRET_MIN = 32
DEMO_PASSWORD_MIN = 8


class Settings(BaseSettings):
    model_config = SettingsConfigDict(
        env_file=".env",
        env_file_encoding="utf-8",
        extra="ignore",
        hide_input_in_errors=True,
    )

    flitt_merchant_id: str = "1549901"
    flitt_secret_key: SecretStr = SecretStr("test")
    flitt_base_url: str = "https://pay.flitt.com"
    flitt_card_mode: Mode = "real"
    flitt_charge_mode: Mode = "real"
    flitt_refund_mode: Mode = "real"
    flitt_callback_base_url: str = ""
    public_base_url: str = "http://localhost:8090"
    ap2_issuer: str = ""
    data_dir: Path = Path("/data")
    database_url: str = ""
    shop_registry_path: Path = Path("/app/config/shops.dev.toml")
    session_secret: SecretStr = SecretStr("")
    demo_user: str = "demo"
    demo_password: SecretStr = SecretStr("")
    token_ttl_seconds: int = 600
    approval_ttl_seconds: int = 900
    signature_max_age_seconds: int = 300
    proposal_ttl_seconds: int = 1800
    session_ttl_seconds: int = 28800
    charge_deadline_seconds: int = 8
    flitt_connect_timeout_seconds: float = 2
    flitt_read_timeout_seconds: float = 5
    reconciler_interval_seconds: float = 30

    @model_validator(mode="after")
    def _derived(self) -> Self:
        """`AP2_ISSUER` defaults to `PUBLIC_BASE_URL` [Q4]; `DATABASE_URL` to the file in
        `DATA_DIR` [Q7]."""
        if not self.ap2_issuer:
            self.ap2_issuer = self.public_base_url
        if not self.database_url:
            self.database_url = f"sqlite+aiosqlite:///{self.data_dir / DATABASE_FILE}"
        return self

    @property
    def keys_dir(self) -> Path:
        return self.data_dir / "keys"
