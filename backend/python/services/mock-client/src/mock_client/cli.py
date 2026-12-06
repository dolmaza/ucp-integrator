"""`python -m mock_client <command>`: `serve`, or one scenario [part 04, 9.4].

Exit status: 0 passed; 1 a step failed (or a proposal or approval expired while
waiting); 2 a usage error (D4 row 25). Nothing ever waits for the keyboard.
"""

import argparse
import asyncio
import sys
from collections.abc import Sequence
from typing import TextIO

import httpx2
import uvicorn

from mock_client.gateway import create_gateway_app
from mock_client.scenarios import SCENARIOS, run_scenario
from mock_client.settings import Settings


def parser() -> argparse.ArgumentParser:
    listing = "\n".join(f"  {name:<14}{s.description}" for name, s in SCENARIOS.items())
    result = argparse.ArgumentParser(
        prog="python -m mock_client",
        description="Plays the gateway, the agent and the shop against the Flitt AP2 layer.",
        epilog=(
            "commands:\n  serve         run the stand-in gateway (both shops) and stay up\n"
            f"{listing}\n\n"
            "settings (environment): MOCK_LAYER_URL, MOCK_SHOP_KEY_A, MOCK_SHOP_KEY_B,\n"
            "MOCK_GATEWAY_PORT, MOCK_DATA_DIR, DEMO_USER, DEMO_PASSWORD"
        ),
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )
    result.add_argument("command", choices=["serve", *SCENARIOS], metavar="command")
    result.add_argument(
        "--auto-approve",
        action="store_true",
        help="do the person's steps through the user-door pages with the demo sign-in "
        "(for tests, not for a demonstration)",
    )
    return result


def main(
    argv: Sequence[str] | None = None,
    *,
    layer_transport: httpx2.AsyncBaseTransport | None = None,
    gateway_transport: httpx2.AsyncBaseTransport | None = None,
    out: TextIO | None = None,
) -> int:
    """Parse `argv` and run the command. The transports are for in-process tests."""
    cli = parser()
    args = cli.parse_args(argv)
    settings = Settings()
    if args.command == "serve":
        uvicorn.run(
            create_gateway_app(settings.data_dir),
            host=settings.gateway_bind,
            port=settings.gateway_port,
        )
        return 0
    if not settings.demo_password:
        # Every scenario ends by reading /audit with the demo session (part 04 9.5).
        cli.error("a scenario needs the demo password in DEMO_PASSWORD (to read /audit)")
    return asyncio.run(
        _run(
            args.command,
            settings,
            args.auto_approve,
            out or sys.stdout,
            layer_transport,
            gateway_transport,
        )
    )


async def _run(
    name: str,
    settings: Settings,
    auto_approve: bool,
    out: TextIO,
    layer_transport: httpx2.AsyncBaseTransport | None,
    gateway_transport: httpx2.AsyncBaseTransport | None,
) -> int:
    async with (
        httpx2.AsyncClient(base_url=settings.layer_url, transport=layer_transport) as layer,
        httpx2.AsyncClient(transport=gateway_transport) as gateway,
    ):
        return await run_scenario(
            name,
            layer_client=layer,
            gateway_client=gateway,
            settings=settings,
            out=out,
            auto_approve=auto_approve,
        )
