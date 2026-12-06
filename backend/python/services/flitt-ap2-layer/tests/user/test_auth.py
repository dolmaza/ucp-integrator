"""Sign-in, sign-out, session renewal, `next`, CSRF, and pages without a session."""

import base64
import json
from collections.abc import Awaitable, Callable
from typing import Any

import httpx2
import pytest

pytestmark = pytest.mark.anyio

DEMO_PASSWORD = "demo-password"


def session_of(client: httpx2.AsyncClient) -> dict[str, object]:
    """The signed session cookie's JSON content (Starlette: base64 payload, then signature)."""
    value = client.cookies["ap2_session"]
    payload = value.split(".")[0]
    return json.loads(base64.b64decode(payload + "=" * (-len(payload) % 4)))


async def login_form(client: httpx2.AsyncClient, csrf_of: Callable[[str], str]) -> str:
    page = await client.get("/login")
    assert page.status_code == 200
    return csrf_of(page.text)


async def test_login_page_has_the_form(
    client: httpx2.AsyncClient, csrf_of: Callable[[str], str]
) -> None:
    page = await client.get("/login")
    assert page.status_code == 200
    assert 'name="name"' in page.text and 'name="password"' in page.text
    assert csrf_of(page.text)
    assert "Demo sign-in, no real identity check" in page.text
    assert page.headers["content-security-policy"].startswith("default-src 'self'")


async def test_sign_in_success(client: httpx2.AsyncClient, csrf_of: Callable[[str], str]) -> None:
    token = await login_form(client, csrf_of)
    form = {"csrf_token": token, "name": "demo", "password": DEMO_PASSWORD}
    answer = await client.post("/login", data=form)
    assert answer.status_code == 303
    assert answer.headers["location"] == "/"
    assert session_of(client)["user"] == "demo"
    assert (await client.get("/card")).status_code == 200


@pytest.mark.parametrize(
    ("name", "password"), [("demo", "wrong-password"), ("other", DEMO_PASSWORD), ("", "")]
)
async def test_sign_in_failure(
    client: httpx2.AsyncClient, csrf_of: Callable[[str], str], name: str, password: str
) -> None:
    token = await login_form(client, csrf_of)
    answer = await client.post(
        "/login", data={"csrf_token": token, "name": name, "password": password}
    )
    assert answer.status_code == 401
    assert "Wrong name or password" in answer.text
    assert "user" not in session_of(client)
    assert (await client.get("/card")).status_code == 303


async def test_sign_in_renews_the_session(
    client: httpx2.AsyncClient, csrf_of: Callable[[str], str]
) -> None:
    before = await login_form(client, csrf_of)
    assert "sid" not in session_of(client)
    await client.post(
        "/login", data={"csrf_token": before, "name": "demo", "password": DEMO_PASSWORD}
    )
    first = session_of(client)
    assert first["sid"] and first["csrf"] != before
    # The token from before sign-in no longer works.
    stale = await client.post("/logout", data={"csrf_token": before})
    assert stale.status_code == 403
    # A second sign-in gets yet another id.
    await client.post(
        "/login",
        data={"csrf_token": str(first["csrf"]), "name": "demo", "password": DEMO_PASSWORD},
    )
    assert session_of(client)["sid"] != first["sid"]


@pytest.mark.parametrize(
    ("next_path", "location"),
    [
        ("/card", "/card"),
        ("/limits/lp_1?x=1", "/limits/lp_1?x=1"),
        ("//evil.example/", "/"),
        ("/\\evil.example", "/"),
        ("https://evil.example/", "/"),
        ("", "/"),
    ],
)
async def test_next_only_through_safe_next(
    client: httpx2.AsyncClient,
    sign_in: Callable[..., Awaitable[str]],
    csrf_of: Callable[[str], str],
    next_path: str,
    location: str,
) -> None:
    token = await login_form(client, csrf_of)
    answer = await client.post(
        "/login",
        data={"csrf_token": token, "name": "demo", "password": DEMO_PASSWORD, "next": next_path},
    )
    assert answer.status_code == 303
    assert answer.headers["location"] == location
    # Signed in already: GET /login goes straight on, through the same rule.
    again = await client.get("/login", params={"next": next_path})
    assert again.status_code == 303
    assert again.headers["location"] == location


async def test_login_form_keeps_a_safe_next_only(client: httpx2.AsyncClient) -> None:
    safe = await client.get("/login", params={"next": "/card"})
    assert 'name="next" value="/card"' in safe.text
    unsafe = await client.get("/login", params={"next": "//evil.example"})
    assert 'name="next" value=""' in unsafe.text


async def test_get_without_session_redirects_to_login(client: httpx2.AsyncClient) -> None:
    answer = await client.get("/card", params={"next": "/limits/lp_1"})
    assert answer.status_code == 303
    assert answer.headers["location"] == "/login?next=%2Fcard%3Fnext%3D%252Flimits%252Flp_1"


async def test_post_without_session_shows_sign_in_link(
    client: httpx2.AsyncClient, csrf_of: Callable[[str], str]
) -> None:
    token = await login_form(client, csrf_of)  # a CSRF token, but nobody signed in
    answer = await client.post("/card", data={"csrf_token": token})
    assert answer.status_code == 401
    assert "Sign in again" in answer.text
    assert 'href="/login"' in answer.text


@pytest.mark.parametrize("path", ["/card", "/logout", "/login"])
@pytest.mark.parametrize("token", [None, "", "wrong-token"])
async def test_post_without_valid_csrf_is_refused(
    client: httpx2.AsyncClient,
    sign_in: Callable[..., Awaitable[str]],
    path: str,
    token: str | None,
) -> None:
    await sign_in(client)
    form = {"name": "demo", "password": DEMO_PASSWORD}
    if token is not None:
        form["csrf_token"] = token
    answer = await client.post(path, data=form)
    assert answer.status_code == 403
    assert "This form has expired" in answer.text
    assert answer.headers["content-type"].startswith("text/html")


async def test_logout_ends_the_session(
    client: httpx2.AsyncClient, sign_in: Callable[..., Awaitable[str]]
) -> None:
    token = await sign_in(client)
    answer = await client.post("/logout", data={"csrf_token": token})
    assert answer.status_code == 303
    assert answer.headers["location"] == "/login"
    assert "user" not in session_of(client)
    assert (await client.get("/card")).status_code == 303


async def test_session_ends_after_its_lifetime(
    client: httpx2.AsyncClient, sign_in: Callable[..., Awaitable[str]], clock: Any
) -> None:
    await sign_in(client)
    clock.advance(28800)
    answer = await client.get("/card")
    assert answer.status_code == 303
    assert answer.headers["location"].startswith("/login?next=")
