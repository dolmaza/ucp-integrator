"""The CLI: `--help`, usage errors (2), a failed step (1), and a full `in-limit` run in
process against the fake layer of `conftest.py` and the stand-in gateway."""

import asyncio
import io
import re
from typing import Any

import httpx2
import pytest
from starlette.applications import Starlette

from mock_client.cli import main
from mock_client.scenarios import run_scenario
from mock_client.settings import Settings
from mock_client.user import Person

Transports = tuple[httpx2.ASGITransport, httpx2.ASGITransport]

IN_LIMIT = [
    "Scenario in-limit: propose limits, the person allows them, one in-limit purchase at "
    "Shop A is paid and its receipt verifies",
    "1. agent to layer: list shops: 2 shops: Shop A, Shop B",
    "2. agent to layer: propose limits, up to 100.00 GEL per purchase and 200.00 GEL in total "
    "at Shop A and Shop B: proposed",
    "3. person to layer: sign in and allow the limits: allowed",
    "4. agent to layer: wait for the limits: confirmed, card Visa 4242",
    "5. agent to gateway: create a checkout at Shop A: 80.00 GEL, 2 items",
    "6. agent: close the checkout and payment mandates: checkout hash <short>",
    "7. agent to layer: request payment, 80.00 GEL at Shop A: allowed, token issued (<short>)",
    "8. Shop A to layer: charge 80.00 GEL with token <short>: Paid (simulated)",
    "9. Shop A: verify the receipt under the layer's keys: verified",
    "10. agent to layer: read the payment request: Paid",
    "11. person to layer: read the audit log: chain verified: yes",
    "Summary: budget 200.00 GEL, spent 80.00 GEL, receipts verified 1",
    "Scenario in-limit: passed",
]


def normalised(text: str) -> list[str]:
    """Output lines with durations and 8-character prefixes replaced."""
    lines = [re.sub(r" \(\d+ ms\)$", "", line) for line in text.splitlines()]
    return [re.sub(r"\S{8}…", "<short>", line) for line in lines]


def run_cli(argv: list[str], transports: Transports) -> tuple[int, str]:
    out = io.StringIO()
    layer, gateway = transports
    status = main(argv, layer_transport=layer, gateway_transport=gateway, out=out)
    return status, out.getvalue()


def test_help_lists_the_scenarios(capsys: pytest.CaptureFixture[str]) -> None:
    with pytest.raises(SystemExit) as done:
        main(["--help"])
    assert done.value.code == 0
    text = capsys.readouterr().out
    assert "in-limit" in text and "serve" in text and "--auto-approve" in text


def test_unknown_scenario_is_a_usage_error(capsys: pytest.CaptureFixture[str]) -> None:
    with pytest.raises(SystemExit) as done:
        main(["no-such-scenario"])
    assert done.value.code == 2
    assert "invalid choice" in capsys.readouterr().err


@pytest.mark.usefixtures("cli_env")
@pytest.mark.parametrize("argv", [["in-limit", "--auto-approve"], ["in-limit"]])
def test_a_scenario_without_password_is_a_usage_error(
    monkeypatch: pytest.MonkeyPatch, transports: Transports, argv: list[str]
) -> None:
    monkeypatch.delenv("DEMO_PASSWORD")
    with pytest.raises(SystemExit) as done:
        run_cli(argv, transports)
    assert done.value.code == 2


@pytest.mark.usefixtures("cli_env")
def test_in_limit_runs_in_order(transports: Transports, fake_layer: Any) -> None:
    status, text = run_cli(["in-limit", "--auto-approve"], transports)
    assert status == 0, text
    assert normalised(text) == IN_LIMIT
    assert fake_layer.calls == [
        "shops",
        "propose",
        "sign_in",
        "allow",
        "read_proposal",
        "payment_request",
        "charge",
        "read_request",
        "audit",
    ]
    tokens = list(fake_layer.tokens)
    assert tokens and all(token not in text for token in tokens)
    # Every signed call verified at the fake layer (each covers the contract's components).
    assert len(fake_layer.signed) == 4


@pytest.mark.usefixtures("cli_env")
def test_auto_approve_saves_a_card_when_the_page_asks(
    transports: Transports, fake_layer: Any
) -> None:
    fake_layer.card_saved = False
    status, text = run_cli(["in-limit", "--auto-approve"], transports)
    assert status == 0, text
    assert "save_card" in fake_layer.calls


@pytest.mark.usefixtures("cli_env")
def test_a_failed_step_prints_the_four_fields_and_exits_1(
    transports: Transports, fake_layer: Any
) -> None:
    fake_layer.deny = ("mandate_scope_mismatch", "payment.allowed_payees")
    status, text = run_cli(["in-limit", "--auto-approve"], transports)
    assert status == 1
    lines = normalised(text)
    failed = lines.index("7. agent to layer: request payment, 80.00 GEL at Shop A: failed")
    assert lines[failed + 1] == "   Blocked: HTTP 403"
    assert lines[failed + 2] == "   code: mandate_scope_mismatch"
    assert lines[failed + 3] == "   rule: payment.allowed_payees"
    assert lines[failed + 4] == "   fix: fix for mandate_scope_mismatch"
    assert re.fullmatch(r"   request_id: req_[0-9a-f]{8}", lines[failed + 5])
    assert lines[-1] == "Scenario in-limit: failed"
    assert "charge" not in fake_layer.calls


@pytest.mark.usefixtures("cli_env")
def test_a_broken_audit_chain_fails_the_scenario(transports: Transports, fake_layer: Any) -> None:
    fake_layer.audit_broken = True
    status, text = run_cli(["in-limit", "--auto-approve"], transports)
    assert status == 1
    lines = normalised(text)
    assert "11. person to layer: read the audit log: failed" in lines
    assert lines[-1] == "Scenario in-limit: failed"


async def wait_without_auto_approve(
    settings: Settings, layer_app: Starlette, gateway_app: Starlette, fake_layer: Any
) -> tuple[int, str]:
    out = io.StringIO()
    async with (
        httpx2.AsyncClient(
            transport=httpx2.ASGITransport(app=layer_app), base_url=settings.layer_url
        ) as layer,
        httpx2.AsyncClient(transport=httpx2.ASGITransport(app=gateway_app)) as gateway,
        httpx2.AsyncClient(
            transport=httpx2.ASGITransport(app=layer_app), base_url=settings.layer_url
        ) as browser,
    ):
        task = asyncio.create_task(
            run_scenario(
                "in-limit", layer_client=layer, gateway_client=gateway, settings=settings, out=out
            )
        )
        # The person: waits for the printed address, then allows the limits in a browser.
        while "Open " not in out.getvalue():
            await asyncio.sleep(0.01)
        address = re.search(r"Open (\S+) and decide", out.getvalue())
        assert address is not None
        await Person(browser, user="demo", password="demo-password").allow_limits(address[1])
        return await task, out.getvalue()


def test_without_auto_approve_the_client_prints_the_address_and_polls(
    settings: Settings, layer_app: Starlette, gateway_app: Starlette, fake_layer: Any
) -> None:
    status, text = asyncio.run(
        wait_without_auto_approve(settings, layer_app, gateway_app, fake_layer)
    )
    assert status == 0, text
    assert "as the agent key (or run again with --auto-approve)" in text
    # Only the audit read uses the demo session; the person decided in the browser.
    assert "person to layer: sign in and allow the limits" not in text
    assert "person to layer: read the audit log: chain verified: yes" in text
    assert fake_layer.calls.count("read_proposal") >= 2
