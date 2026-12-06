"""Environment-driven settings. Secrets stay in .env, which is git-ignored."""

import os
from dataclasses import dataclass
from pathlib import Path

DEFAULT_HOME = Path.home() / ".local" / "share" / "ucp-gateway"


@dataclass(frozen=True)
class Settings:
    public_base_url: str
    merchant_url: str
    """The UCP merchant's base URL (the UCP integrator). Never taken from the merchant's own profile."""
    data_dir: Path
    signing_key_path: Path
    encryption_key: str
    """32 random bytes, base64url. Encrypts personal fields in the vault."""

    @property
    def profile_url(self) -> str:
        return f"{self.public_base_url.rstrip('/')}/.well-known/ucp"

    @classmethod
    def from_env(cls) -> "Settings":
        merchant_url = os.environ["GATEWAY_MERCHANT_URL"].strip().rstrip("/")
        if not merchant_url.startswith(("http://", "https://")):
            raise ValueError("GATEWAY_MERCHANT_URL must be an http(s) URL")
        return cls(
            public_base_url=os.environ["GATEWAY_PUBLIC_BASE_URL"],
            merchant_url=merchant_url,
            data_dir=Path(os.environ.get("GATEWAY_DATA_DIR", DEFAULT_HOME)).expanduser(),
            signing_key_path=Path(os.environ.get("GATEWAY_SIGNING_KEY_PATH", DEFAULT_HOME / "agent-signing-key.pem")).expanduser(),
            encryption_key=os.environ["GATEWAY_ENCRYPTION_KEY"],
        )
