"""Fail-fast start-up checks [N5, Q6, R6; D1 row 13].

Each check is a function `Settings -> list[str]`: one line per problem, naming the
variable or file, what is allowed and the fix, never a value. `CHECKS` is the list the
service runs; a later task adds a check by appending to it. Any problem: every line goes
to stderr and the process exits with status 2.
"""

import re
import sqlite3
import sys
import tomllib
from collections.abc import Callable
from pathlib import Path

from pydantic import ValidationError
from sqlalchemy.engine import make_url

from ap2_mandates.keys import load_jwk
from flitt_ap2_layer.api.middleware import host_of
from flitt_ap2_layer.db.schema import SCHEMA_VERSION
from flitt_ap2_layer.keys import key_paths
from flitt_ap2_layer.log import get_logger
from flitt_ap2_layer.settings import DEMO_PASSWORD_MIN, SESSION_SECRET_MIN, Settings

type Check = Callable[[Settings], list[str]]

EXIT_STATUS = 2
ENV_FILE = "services/flitt-ap2-layer/.env"
_HEX64 = re.compile(r"^[0-9a-fA-F]{64}$")
_RESET_SCHEMA = "python -m flitt_ap2_layer.reset --schema --yes"


def check_secrets(settings: Settings) -> list[str]:
    """`SESSION_SECRET` and `DEMO_PASSWORD` set and long enough (D1 row 12)."""
    problems = []
    fix = f"run `uv run python tools/dev_init.py`, or set it in {ENV_FILE}"
    for name, secret, minimum in (
        ("SESSION_SECRET", settings.session_secret, SESSION_SECRET_MIN),
        ("DEMO_PASSWORD", settings.demo_password, DEMO_PASSWORD_MIN),
    ):
        length = len(secret.get_secret_value())
        if length == 0:
            problems.append(f"{name} is empty; it must be at least {minimum} characters; {fix}")
        elif length < minimum:
            problems.append(f"{name} is too short; it must be at least {minimum} characters; {fix}")
    return problems


def check_registry(settings: Settings) -> list[str]:
    """The registry file exists, parses, and every `shop_key_sha256` is 64 hex characters."""
    path = settings.shop_registry_path
    if not path.is_file():
        return [
            "SHOP_REGISTRY_PATH names no file; it must point at a shops TOML file; set it to "
            "the path of config/shops.dev.toml or config/shops.toml"
        ]
    try:
        data = tomllib.loads(path.read_text(encoding="utf-8"))
    except (OSError, UnicodeDecodeError, tomllib.TOMLDecodeError):
        return [
            "SHOP_REGISTRY_PATH file is not valid TOML; it must hold [[shop]] entries; "
            "correct the file"
        ]
    shops = data.get("shop", [])
    if not isinstance(shops, list):
        return ["SHOP_REGISTRY_PATH file: `shop` must be an array of tables ([[shop]])"]
    problems = []
    for index, entry in enumerate(shops, start=1):
        digest = entry.get("shop_key_sha256") if isinstance(entry, dict) else None
        if not isinstance(digest, str) or not _HEX64.fullmatch(digest):
            problems.append(
                f"SHOP_REGISTRY_PATH file, shop entry {index}: shop_key_sha256 must be 64 hex "
                "characters; put the SHA-256 hex of that shop's key there "
                '(python -c "import hashlib,sys;print(hashlib.sha256(sys.argv[1].encode())'
                '.hexdigest())" <key>)'
            )
    return problems


def check_key_files(settings: Settings) -> list[str]:
    """A key file that exists must hold a P-256 JWK; a missing one is created at start."""
    problems = []
    for role, path in key_paths(settings.keys_dir).items():
        if not path.exists():
            continue
        try:
            load_jwk(path)
        except (OSError, ValueError, KeyError):
            problems.append(
                f"key file keys/{path.name} in DATA_DIR is not a readable P-256 JWK; restore "
                f"the {role} key from a backup (a new key orphans every mandate signed so far)"
            )
    return problems


def _database_path(settings: Settings) -> Path | None:
    database = make_url(settings.database_url).database
    return Path(database) if database and database != ":memory:" else None


def check_database(settings: Settings) -> list[str]:
    """An existing database file carries this code's schema number, and does not hold a
    saved simulated card while `FLITT_CHARGE_MODE=real` [R6]."""
    path = _database_path(settings)
    if path is None or not path.exists():
        return []
    try:
        with sqlite3.connect(f"file:{path}?mode=ro", uri=True) as conn:
            has_tables = conn.execute(
                "SELECT 1 FROM sqlite_master WHERE type='table' LIMIT 1"
            ).fetchone()
            if has_tables is None:
                return []
            found = conn.execute("PRAGMA user_version").fetchone()[0]
            if found != SCHEMA_VERSION:
                return [
                    f"database schema number differs from the code's ({SCHEMA_VERSION}); "
                    f"stop the service and run `{_RESET_SCHEMA}`"
                ]
            simulated = conn.execute(
                "SELECT 1 FROM cards WHERE state='saved' AND simulated=1 LIMIT 1"
            ).fetchone()
    except sqlite3.Error:
        return [
            "DATABASE_URL file cannot be read as SQLite; check DATA_DIR, or move the file "
            f"away and start again, or run `{_RESET_SCHEMA}`"
        ]
    if simulated is not None and settings.flitt_charge_mode == "real":
        return [
            "FLITT_CHARGE_MODE is real but the saved card is simulated; save a real card "
            "at /card with FLITT_CARD_MODE=real, or set FLITT_CHARGE_MODE=simulated"
        ]
    return []


CHECKS: list[Check] = [check_secrets, check_registry, check_key_files, check_database]


def run_checks(settings: Settings, checks: list[Check] | None = None) -> list[str]:
    """Every problem line of every check, in order."""
    return [line for check in (CHECKS if checks is None else checks) for line in check(settings)]


def warnings(settings: Settings) -> list[str]:
    """Not problems, one log line each [N5, Q6]."""
    if not settings.flitt_callback_base_url:
        return [
            "FLITT_CALLBACK_BASE_URL is empty; Flitt callbacks are off and status reads "
            "decide every outcome"
        ]
    if host_of(settings.flitt_callback_base_url) == host_of(settings.public_base_url):
        return [
            "FLITT_CALLBACK_BASE_URL has the same host as PUBLIC_BASE_URL; the tunnel filter is off"
        ]
    return []


def _exit(lines: list[str]) -> None:
    for line in lines:
        print(line, file=sys.stderr)
    raise SystemExit(EXIT_STATUS)


def load_settings() -> Settings:
    """Settings from the environment; a bad value exits with one line per variable."""
    try:
        return Settings()
    except ValidationError as exc:
        lines = []
        for error in exc.errors(include_input=False, include_url=False):
            name = ".".join(str(part) for part in error["loc"]).upper()
            lines.append(f"{name}: {error['msg']}; correct it in {ENV_FILE}")
        _exit(lines)
        raise  # unreachable: _exit raises


def check_or_exit(settings: Settings) -> None:
    """Run every check; on any problem print the lines and exit with status 2."""
    problems = run_checks(settings)
    if problems:
        _exit(problems)
    log = get_logger("flitt_ap2_layer.startup")
    for line in warnings(settings):
        log.warning("startup_warning", message=line)
