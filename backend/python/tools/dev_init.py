"""Write `services/flitt-ap2-layer/.env` for the offline profile [Q7, Q8].

    uv run python tools/dev_init.py      (from backend/python)

Starts from `.env.example`. Fills a random `SESSION_SECRET` and `DEMO_PASSWORD` and sets
the three Flitt modes to `simulated`, but never overwrites a value the `.env` already
has. Prints variable names only, never a value. The file is written with mode 0600.
"""

import os
import secrets
import sys
from pathlib import Path

SERVICE = Path(__file__).resolve().parent.parent / "services" / "flitt-ap2-layer"
EXAMPLE = SERVICE / ".env.example"
TARGET = SERVICE / ".env"

GENERATED = {
    "SESSION_SECRET": lambda: secrets.token_urlsafe(48),
    "DEMO_PASSWORD": lambda: secrets.token_urlsafe(12),
}
OFFLINE = {
    "FLITT_CARD_MODE": "simulated",
    "FLITT_CHARGE_MODE": "simulated",
    "FLITT_REFUND_MODE": "simulated",
}


def _split(line: str) -> tuple[str, str] | None:
    """`NAME=value` of a setting line, or None for a comment or blank line."""
    stripped = line.strip()
    if not stripped or stripped.startswith("#") or "=" not in stripped:
        return None
    name, _, value = stripped.partition("=")
    return name.strip(), value.strip()


def _read(path: Path) -> dict[str, str]:
    if not path.is_file():
        return {}
    pairs = (_split(line) for line in path.read_text(encoding="utf-8").splitlines())
    return dict(pair for pair in pairs if pair is not None)


def main() -> int:
    if not EXAMPLE.is_file():
        print(f"missing {EXAMPLE.name} in {SERVICE}", file=sys.stderr)
        return 1
    existing = _read(TARGET)
    out: list[str] = []
    seen: set[str] = set()
    filled: list[str] = []
    for line in EXAMPLE.read_text(encoding="utf-8").splitlines():
        pair = _split(line)
        if pair is None:
            out.append(line)
            continue
        name, example_value = pair
        seen.add(name)
        if existing.get(name):
            value = existing[name]
        elif name in GENERATED:
            value = GENERATED[name]()
            filled.append(name)
        elif name in OFFLINE:
            value = OFFLINE[name]
            filled.append(name)
        else:
            value = existing.get(name, example_value)
        out.append(f"{name}={value}")
    extra = [f"{name}={value}" for name, value in existing.items() if name not in seen]
    if extra:
        out += ["", "# Kept from the earlier .env.", *extra]
    fd = os.open(TARGET, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(fd, "w", encoding="utf-8") as file:
        file.write("\n".join(out) + "\n")
    TARGET.chmod(0o600)
    print(f"wrote {TARGET.relative_to(SERVICE.parent.parent)}")
    for name in filled:
        print(f"  set {name}")
    kept = [name for name in seen if existing.get(name)]
    if kept:
        print(f"  kept {len(kept)} existing values")
    print("The demo password is in that file (DEMO_USER / DEMO_PASSWORD).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
