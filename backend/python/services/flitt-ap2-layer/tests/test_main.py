"""Health, JWKS, start-up checks and the module-level app."""

import sqlite3
from collections.abc import Callable
from pathlib import Path
from typing import Any

import httpx2
import pytest
from fastapi import FastAPI

from flitt_ap2_layer import startup
from flitt_ap2_layer.context import AppContext
from flitt_ap2_layer.db.schema import SCHEMA_VERSION
from flitt_ap2_layer.settings import Settings

from .conftest import FixedClock

pytestmark = pytest.mark.anyio

HEALTH_FIELDS = {
    "db",
    "keys",
    "registry",
    "card_saved",
    "flitt_card_mode",
    "flitt_charge_mode",
    "flitt_refund_mode",
    "callback_base_url_set",
    "reconciler_last_run",
    "reconciler_ok",
    "callbacks_bad_signature",
    "flitt_last_error",
}


async def test_healthz_200_with_every_field(client: httpx2.AsyncClient) -> None:
    response = await client.get("/healthz")
    assert response.status_code == 200
    body = response.json()
    assert set(body) == HEALTH_FIELDS
    assert body["db"] and body["keys"] and body["registry"] and body["reconciler_ok"]
    assert body["flitt_charge_mode"] == "simulated"
    assert body["callback_base_url_set"] is False
    assert body["reconciler_last_run"] is None and body["flitt_last_error"] is None
    assert response.headers["x-request-id"]


async def test_healthz_reads_values_later_tasks_set(
    client: httpx2.AsyncClient, ctx: AppContext, clock: FixedClock
) -> None:
    ctx.health.reconciler_last_run = clock()
    ctx.health.count_bad_signature()
    ctx.health.record_flitt_error(TimeoutError("body never shown"), clock())
    ctx.health.card_saved = True
    body = (await client.get("/healthz")).json()
    assert body["reconciler_last_run"] == "2026-12-06T10:15:00Z"
    assert body["callbacks_bad_signature"] == 1
    assert body["flitt_last_error"] == {"error": "TimeoutError", "at": "2026-12-06T10:15:00Z"}
    assert body["card_saved"] is True


async def test_healthz_503_when_the_reconciler_is_stale(
    client: httpx2.AsyncClient, ctx: AppContext, clock: FixedClock
) -> None:
    ctx.health.reconciler_last_run = clock()
    clock.advance(119)
    assert (await client.get("/healthz")).status_code == 200
    clock.advance(1)
    response = await client.get("/healthz")
    assert response.status_code == 503
    assert response.json()["reconciler_ok"] is False


async def test_healthz_503_when_the_registry_is_gone(
    client: httpx2.AsyncClient, settings: Settings
) -> None:
    settings.shop_registry_path.unlink()
    response = await client.get("/healthz")
    assert response.status_code == 503
    assert response.json()["registry"] is False


async def test_jwks_lists_consent_and_receipt_keys(
    client: httpx2.AsyncClient, ctx: AppContext
) -> None:
    response = await client.get("/.well-known/jwks.json")
    assert response.status_code == 200
    keys = response.json()["keys"]
    assert [key["ap2_role"] for key in keys] == ["consent", "receipt"]
    assert [key["kid"] for key in keys] == [ctx.keys.consent_kid, ctx.keys.receipt_kid]
    for key in keys:
        assert key["alg"] == "ES256" and key["use"] == "sig" and "d" not in key


async def test_keys_survive_a_restart(make_app: Callable[..., Any], settings: Settings) -> None:
    first: FastAPI = await make_app()
    second: FastAPI = await make_app(settings)
    assert first.state.ctx.keys.consent_kid == second.state.ctx.keys.consent_kid
    path = settings.keys_dir / "consent.jwk.json"
    assert path.stat().st_mode & 0o777 == 0o600


# Start-up checks -----------------------------------------------------------------------


def _write_db(settings: Settings, *, version: int, simulated_card: bool = False) -> None:
    path = settings.data_dir / "ap2-layer.db"
    path.parent.mkdir(parents=True, exist_ok=True)
    with sqlite3.connect(path) as conn:
        conn.execute("CREATE TABLE cards (id, state, simulated)")
        if simulated_card:
            conn.execute("INSERT INTO cards VALUES ('card_1', 'saved', 1)")
        conn.execute(f"PRAGMA user_version={version}")


def _exit_lines(settings: Settings, capsys: pytest.CaptureFixture[str]) -> tuple[int, list[str]]:
    with pytest.raises(SystemExit) as caught:
        startup.check_or_exit(settings)
    lines = capsys.readouterr().err.strip().splitlines()
    return int(str(caught.value.code)), lines


def test_valid_settings_pass(settings: Settings) -> None:
    assert startup.run_checks(settings) == []


@pytest.mark.parametrize(
    ("overrides", "names"),
    [
        ({"session_secret": ""}, "SESSION_SECRET"),
        ({"session_secret": "short-secret-value"}, "SESSION_SECRET"),
        ({"demo_password": ""}, "DEMO_PASSWORD"),
        ({"demo_password": "pw-1234"}, "DEMO_PASSWORD"),
    ],
)
def test_secret_problems_give_one_line_without_the_value(
    make_settings: Callable[..., Settings],
    capsys: pytest.CaptureFixture[str],
    overrides: dict[str, str],
    names: str,
) -> None:
    status, lines = _exit_lines(make_settings(**overrides), capsys)
    assert status == 2
    assert len(lines) == 1 and lines[0].startswith(names)
    for value in overrides.values():
        if value:
            assert value not in lines[0]


def test_missing_registry_file(
    make_settings: Callable[..., Settings], tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    missing = tmp_path / "nowhere" / "secret-path-shops.toml"
    status, lines = _exit_lines(make_settings(shop_registry_path=missing), capsys)
    assert status == 2 and len(lines) == 1
    assert lines[0].startswith("SHOP_REGISTRY_PATH") and "secret-path" not in lines[0]


def test_placeholder_hash_in_registry(
    make_settings: Callable[..., Settings], tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    registry = tmp_path / "bad.toml"
    registry.write_text('[[shop]]\nid = "a"\nshop_key_sha256 = "<64 hex chars>"\n')
    status, lines = _exit_lines(make_settings(shop_registry_path=registry), capsys)
    assert status == 2 and len(lines) == 1
    assert "shop_key_sha256" in lines[0] and "<64 hex chars>" not in lines[0]


def test_schema_number_mismatch_names_the_reset_command(
    settings: Settings, capsys: pytest.CaptureFixture[str]
) -> None:
    _write_db(settings, version=SCHEMA_VERSION + 1)
    status, lines = _exit_lines(settings, capsys)
    assert status == 2 and len(lines) == 1
    assert "python -m flitt_ap2_layer.reset --schema --yes" in lines[0]


def test_saved_simulated_card_with_real_charge_mode(
    make_settings: Callable[..., Settings], capsys: pytest.CaptureFixture[str]
) -> None:
    settings = make_settings(flitt_charge_mode="real")
    _write_db(settings, version=SCHEMA_VERSION, simulated_card=True)
    status, lines = _exit_lines(settings, capsys)
    assert status == 2 and len(lines) == 1 and "FLITT_CHARGE_MODE" in lines[0]
    simulated_too = make_settings(flitt_charge_mode="simulated")
    assert startup.run_checks(simulated_too) == []


def test_bad_key_file(settings: Settings, capsys: pytest.CaptureFixture[str]) -> None:
    settings.keys_dir.mkdir(parents=True)
    (settings.keys_dir / "receipt.jwk.json").write_text('{"kty": "oct", "k": "c2VjcmV0"}')
    status, lines = _exit_lines(settings, capsys)
    assert status == 2 and len(lines) == 1 and "receipt.jwk.json" in lines[0]
    assert "c2VjcmV0" not in lines[0]


def test_two_problems_give_two_lines(
    make_settings: Callable[..., Settings], capsys: pytest.CaptureFixture[str]
) -> None:
    status, lines = _exit_lines(make_settings(session_secret="", demo_password=""), capsys)
    assert status == 2 and len(lines) == 2


def test_a_later_task_adds_a_check_by_appending(
    settings: Settings, monkeypatch: pytest.MonkeyPatch
) -> None:
    monkeypatch.setattr(startup, "CHECKS", [*startup.CHECKS, lambda s: ["EXTRA problem"]])
    assert startup.run_checks(settings) == ["EXTRA problem"]


def test_bad_mode_value_from_the_environment(
    monkeypatch: pytest.MonkeyPatch, tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    monkeypatch.chdir(tmp_path)  # no .env here
    monkeypatch.setenv("FLITT_CHARGE_MODE", "sandbox-xyz")
    with pytest.raises(SystemExit) as caught:
        startup.load_settings()
    lines = capsys.readouterr().err.strip().splitlines()
    assert caught.value.code == 2 and len(lines) == 1
    assert lines[0].startswith("FLITT_CHARGE_MODE") and "sandbox-xyz" not in lines[0]


def test_warnings_for_the_callback_url(make_settings: Callable[..., Settings]) -> None:
    assert "empty" in startup.warnings(make_settings())[0]
    same = make_settings(flitt_callback_base_url="http://localhost:9999")
    assert "tunnel filter is off" in startup.warnings(same)[0]
    assert (
        startup.warnings(make_settings(flitt_callback_base_url="https://x.trycloudflare.com")) == []
    )


def test_module_app_runs_the_checks_and_exits(
    monkeypatch: pytest.MonkeyPatch, tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    from flitt_ap2_layer import main

    monkeypatch.chdir(tmp_path)
    monkeypatch.setenv("DATA_DIR", str(tmp_path / "data"))
    monkeypatch.setenv("SHOP_REGISTRY_PATH", str(tmp_path / "none.toml"))
    monkeypatch.delenv("SESSION_SECRET", raising=False)
    monkeypatch.setenv("DEMO_PASSWORD", "long-enough")
    with pytest.raises(SystemExit) as caught:
        _ = main.app
    err = capsys.readouterr().err
    assert caught.value.code == 2
    assert "SESSION_SECRET is empty" in err and "SHOP_REGISTRY_PATH" in err
