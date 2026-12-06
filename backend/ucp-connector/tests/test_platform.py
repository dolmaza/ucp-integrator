"""Seam 3: the platform over HTTP, the way a shopper's browser uses it."""

import re

import pytest

from conftest import add_shopper, offer

pytestmark = pytest.mark.anyio


class Browser:
    def __init__(self, harness):
        self.http = harness.http()

    async def get(self, path: str):
        return await self.http.get(path)

    async def form(self, path: str, data: dict | None = None, csrf: bool = True):
        if "gw_csrf" not in self.http.cookies:
            await self.http.get("/login")
        payload = dict(data or {})
        if csrf:
            payload["csrf"] = self.http.cookies["gw_csrf"]
        return await self.http.post(path, data=payload)

    async def login(self, email: str, password: str):
        response = await self.form("/login", {"email": email, "password": password})
        assert response.status_code == 303, response.text
        return self


async def logged_in(harness, shopper) -> Browser:
    return await Browser(harness).login(shopper.email, shopper.password)


async def offer_page(harness, shopper, card_label="ok") -> tuple[str, str]:
    async with harness.mcp(shopper.token) as tools:
        shown, _ = await offer(tools, [("var_runner_42", 1), ("var_runner_43", 1)], card_label=card_label)
    return f"/offers/{shown['offer_id']}", shown["offer_id"]


async def test_register_issue_a_token_and_use_it_from_an_mcp_client(harness):
    browser = Browser(harness)
    response = await browser.form("/register", {"email": "eka@example.ge", "password": "long enough pass"})
    assert response.status_code == 303

    page = await browser.form("/connector/token")
    url = re.search(r"https://gateway\.test/mcp/[A-Za-z0-9_-]+", page.text).group(0)

    async with harness.mcp(url.rsplit("/", 1)[1]) as tools:
        context = await tools.call("get_shopping_context")
    assert context == {"addresses": [], "cards": []}


async def test_a_regenerated_token_replaces_the_old_one(harness, shopper):
    browser = await logged_in(harness, shopper)
    await browser.form("/connector/token")

    async with harness.http() as http:
        response = await http.post(f"/mcp/{shopper.token}", json={"jsonrpc": "2.0", "id": 1, "method": "tools/list"})
    assert response.status_code == 401


async def test_forms_without_the_csrf_token_are_refused(harness, shopper):
    browser = await logged_in(harness, shopper)

    response = await browser.form("/addresses/home/delete", csrf=False)

    assert response.status_code == 403


async def test_the_session_cookie_is_httponly_secure_and_samesite_strict(harness, shopper):
    browser = Browser(harness)
    await browser.form("/login", {"email": shopper.email, "password": shopper.password})
    response = await browser.form("/login", {"email": shopper.email, "password": shopper.password})

    cookie = response.headers["set-cookie"].lower()
    assert "httponly" in cookie and "secure" in cookie and "samesite=strict" in cookie


async def test_the_offer_page_needs_a_login(harness, shopper):
    path, _ = await offer_page(harness, shopper)

    response = await Browser(harness).get(path)

    assert response.status_code == 303
    assert response.headers["location"].startswith("/login")


async def test_the_offer_page_shows_every_option_and_the_labels(harness, shopper):
    path, _ = await offer_page(harness, shopper)
    browser = await logged_in(harness, shopper)

    page = (await browser.get(path)).text

    assert "შავი სპორტული ფეხსაცმელი 42 / შავი" in page and "შავი სპორტული ფეხსაცმელი 43 / შავი" in page
    assert "194.00 GEL" in page
    assert "home" in page and "ok" in page


async def test_another_user_cannot_see_or_accept_my_offer(harness, shopper):
    path, _ = await offer_page(harness, shopper)
    intruder = add_shopper(harness, email="intruder@example.ge")
    browser = await logged_in(harness, intruder)

    assert (await browser.get(path)).status_code == 404
    assert (await browser.form(f"{path}/accept/1")).status_code == 404
    assert harness.merchant.orders == {}


async def test_accepting_on_the_platform_pays_and_the_agent_sees_it(harness, shopper):
    path, offer_id = await offer_page(harness, shopper)
    browser = await logged_in(harness, shopper)

    response = await browser.form(f"{path}/accept/2")

    assert response.status_code == 303
    async with harness.mcp(shopper.token) as tools:
        state = await tools.call("get_offer", offer_id=offer_id)
    assert state["status"] == "accepted"
    assert (state["purchase"]["status"], state["purchase"]["option"]) == ("paid", 2)
    assert len(harness.merchant.orders) == 1


async def test_accepting_without_the_csrf_token_is_refused(harness, shopper):
    path, _ = await offer_page(harness, shopper)
    browser = await logged_in(harness, shopper)

    assert (await browser.form(f"{path}/accept/1", csrf=False)).status_code == 403
    assert harness.merchant.orders == {}


async def test_rejecting_on_the_platform_closes_the_offer(harness, shopper):
    path, offer_id = await offer_page(harness, shopper)
    browser = await logged_in(harness, shopper)

    await browser.form(f"{path}/reject")

    async with harness.mcp(shopper.token) as tools:
        assert (await tools.call("get_offer", offer_id=offer_id))["status"] == "rejected"


async def test_the_purchases_page_links_to_the_stores_order(harness, shopper):
    path, _ = await offer_page(harness, shopper)
    browser = await logged_in(harness, shopper)
    await browser.form(f"{path}/accept/1")

    page = (await browser.get("/purchases")).text

    assert 'href="https://shop.example/orders/1000"' in page and "GE-1000" in page


async def test_adding_a_card_stores_only_a_token_and_the_last_four_digits(harness, shopper):
    browser = await logged_in(harness, shopper)

    accepted = await browser.form("/cards", {"label": "ბარათი", "number": "5555 5555 5555 4444", "expiry": "12/30", "cvc": "123"})
    refused = await browser.form("/cards", {"label": "real", "number": "4242 4242 4242 4241", "expiry": "12/30", "cvc": "123"})

    assert accepted.status_code == 303
    assert refused.status_code == 400
    cards = harness.app.state.vault.cards(shopper.user_id)
    assert {"label": "ბარათი", "brand": "mastercard", "last4": "4444", "default": False} in cards
    stored = harness.app.state.service.db.execute("SELECT * FROM cards").fetchall()
    assert not any("5555555555554444" in str(tuple(row)) for row in stored)


async def test_addresses_are_managed_on_the_platform(harness, shopper):
    browser = await logged_in(harness, shopper)

    await browser.form("/addresses", {"label": "აგარაკი", "first_name": "ნინო", "last_name": "ბერიძე", "phone_number": "+995555000111",
                                      "street_address": "წყნეთის 5", "address_locality": "წყნეთი", "address_country": "GE", "postal_code": "0192"})
    await browser.form("/addresses/office/delete")

    async with harness.mcp(shopper.token) as tools:
        context = await tools.call("get_shopping_context")
    assert {a["label"] for a in context["addresses"]} == {"home", "აგარაკი"}


async def test_addresses_can_be_edited_renamed_and_made_default(harness, shopper):
    browser = await logged_in(harness, shopper)

    edit_view = await browser.get("/addresses?edit=office")
    assert edit_view.status_code == 200
    assert 'action="/addresses/office/edit"' in edit_view.text

    response = await browser.form("/addresses/office/edit", {
        "label": "სამსახური",
        "first_name": "ნინო",
        "last_name": "ბერიძე",
        "phone_number": "+995599000999",
        "street_address": "აბაშიძის 22",
        "address_locality": "თბილისი",
        "postal_code": "0179",
        "address_country": "GE",
        "default": "on",
    })
    assert response.status_code == 303

    addresses = {a["label"]: a for a in harness.app.state.vault.addresses(shopper.user_id)}
    assert "office" not in addresses
    assert addresses["სამსახური"]["street_address"] == "აბაშიძის 22"
    assert addresses["სამსახური"]["phone_number"] == "+995599000999"
    assert addresses["სამსახური"]["default"] is True
    assert addresses["home"]["default"] is False


async def test_editing_an_address_rejects_duplicate_label_and_unknown_label(harness, shopper):
    browser = await logged_in(harness, shopper)

    dup = await browser.form("/addresses/office/edit", {
        "label": "home",
        "first_name": "ნინო",
        "last_name": "ბერიძე",
        "phone_number": "+995599000999",
        "street_address": "აბაშიძის 22",
        "address_locality": "თბილისი",
        "postal_code": "0179",
        "address_country": "GE",
    })
    assert dup.status_code == 400
    assert "აბაშიძის 22" in dup.text

    missing = await browser.form("/addresses/nonexistent/edit", {
        "label": "other",
        "first_name": "ნინო",
        "last_name": "ბერიძე",
        "phone_number": "+995599000999",
        "street_address": "აბაშიძის 22",
        "address_locality": "თბილისი",
    })
    assert missing.status_code == 404


async def test_platform_pages_are_georgian_first(harness, shopper):
    browser = await logged_in(harness, shopper)
    offer_path, _ = await offer_page(harness, shopper)

    for path in ("/", offer_path, "/purchases", "/cards", "/addresses", "/addresses?edit=home"):
        res = await browser.get(path)
        assert res.status_code == 200, path
        assert 'lang="ka"' in res.text
        for jargon in ("Human-in-the-Loop", "Zero-PII", "AES-256-GCM", "Policy Engine", "RFC 9421", "Default-Deny", "MCP Shopping Gateway"):
            assert jargon not in res.text, f"{jargon} leaked on {path}"

    for auth_path in ("/login", "/register"):
        res = await Browser(harness).get(auth_path)
        assert res.status_code == 200, auth_path
        for jargon in ("Zero-PII", "AES-256-GCM", "RFC 9421", "Human-in-the-Loop", "scrypt", "MCP Shopping Gateway"):
            assert jargon not in res.text, f"{jargon} leaked on {auth_path}"

    assert (await browser.get("/static/gateway.css")).status_code == 200
