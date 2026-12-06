"""The user door's CSRF token [E, P5, N11b, D3 row 31].

One random token per session, kept in the signed session cookie and sent back by every
page form in the hidden field `csrf_token`. A POST is accepted only when the field equals
the session's token (`secrets.compare_digest`). Sign-in replaces the token, so a token
seen before sign-in is useless after it.
"""

import secrets

from starlette.requests import Request

FIELD = "csrf_token"
SESSION_KEY = "csrf"


def new_token(request: Request) -> str:
    """Give the session a fresh token and return it."""
    token = secrets.token_urlsafe(32)
    request.session[SESSION_KEY] = token
    return token


def token_for(request: Request) -> str:
    """The session's token, created on first use."""
    token = request.session.get(SESSION_KEY)
    if isinstance(token, str) and token:
        return token
    return new_token(request)


def is_valid(request: Request, submitted: object) -> bool:
    """True when `submitted` equals the session's token. No session token never matches."""
    expected = request.session.get(SESSION_KEY)
    if not isinstance(expected, str) or not expected or not isinstance(submitted, str):
        return False
    return secrets.compare_digest(expected.encode(), submitted.encode())
