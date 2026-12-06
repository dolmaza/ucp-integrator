"""Display filters for every page [P2], registered on the templates' Jinja environment."""

import re
import unicodedata
from datetime import datetime
from zoneinfo import ZoneInfo

from jinja2 import Environment
from markupsafe import Markup, escape

from flitt_ap2_layer.web.status import Status

TBILISI = ZoneInfo("Asia/Tbilisi")
_MONTHS = ("Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec")
# Bidi controls and isolates (U+200E/F, U+202A-E, U+2066-9) besides the Cc/Cf categories.
_BIDI = re.compile("[‎‏‪-‮⁦-⁩]")


def money(minor: int, currency: str) -> str:
    """Minor units to "80.00 GEL": two decimals, the currency code after the number."""
    sign = "-" if minor < 0 else ""
    whole, cents = divmod(abs(minor), 100)
    return f"{sign}{whole}.{cents:02d} {currency}"


def when(epoch_seconds: int) -> str:
    """Epoch seconds to "6 Dec 2026, 14:05" in Asia/Tbilisi."""
    moment = datetime.fromtimestamp(epoch_seconds, TBILISI)
    return f"{moment.day} {_MONTHS[moment.month - 1]} {moment.year}, {moment:%H:%M}"


def short_kid(kid: str) -> str:
    """The first 8 characters of a key id with an ellipsis, always as "agent key …"."""
    return f"agent key {kid[:8]}…"


def agent_text(text: str | None, limit: int | None = None) -> str:
    """Text from the agent with control and direction-changing characters removed [R8h],
    cut to `limit` characters when given (item titles: 80). Autoescape still applies."""
    if not text:
        return ""
    kept = "".join(
        ch
        for ch in _BIDI.sub("", text)
        if ch in "\n " or unicodedata.category(ch) not in {"Cc", "Cf"}
    )
    if limit is not None and len(kept) > limit:
        kept = kept[: limit - 1] + "…"
    return kept


def stamp(status: Status, lang: str = "en") -> Markup:
    """A state stamp: the word, uppercase by style, on its colour's wash [P1, P9]."""
    return Markup('<span class="stamp stamp-{}">{}</span>').format(
        status.colour, escape(status.word(lang))
    )


def register(env: Environment) -> None:
    env.filters["money"] = money
    env.filters["when"] = when
    env.filters["short_kid"] = short_kid
    env.filters["agent_text"] = agent_text
    env.filters["stamp"] = stamp
