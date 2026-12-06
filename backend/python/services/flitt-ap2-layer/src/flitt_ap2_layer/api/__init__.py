"""Routers of the JSON doors and the user door, and helpers shared by them."""

from datetime import UTC, datetime


def rfc3339(epoch_seconds: int) -> str:
    """A time on a JSON door: RFC 3339 in UTC with `Z` and whole seconds (D3 row 15)."""
    return datetime.fromtimestamp(epoch_seconds, UTC).strftime("%Y-%m-%dT%H:%M:%SZ")
