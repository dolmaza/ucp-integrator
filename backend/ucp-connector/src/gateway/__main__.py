import os

import uvicorn

from gateway.app import create_app
from gateway.config import Settings


def main() -> None:
    port = int(os.environ.get("GATEWAY_PORT", "8787"))
    host = os.environ.get("GATEWAY_HOST", "127.0.0.1")
    uvicorn.run(create_app(Settings.from_env()), host=host, port=port, proxy_headers=False)


if __name__ == "__main__":
    main()
