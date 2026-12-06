"""Seam 1: catalog tools end to end, through HTTP, against the fake merchant."""

import pytest

pytestmark = pytest.mark.anyio


async def test_mcp_refuses_a_request_without_a_valid_connector_token(harness):
    async with harness.http() as http:
        response = await http.post("/mcp/not-a-token", json={"jsonrpc": "2.0", "id": 1, "method": "tools/list"})

    assert response.status_code == 401


async def test_search_returns_prices_variants_and_untrusted_text(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        result = await tools.call("search_products", query="ფეხსაცმელი")

    runner = next(p for p in result["products"] if p["product_id"] == "prod_runner")
    assert runner["price"] == {"amount": 18_900, "currency": "GEL", "display": "189.00 GEL"}
    assert runner["untrusted"]["title"] == "შავი სპორტული ფეხსაცმელი"
    assert {v["variant_id"] for v in runner["variants"]} == {"var_runner_42", "var_runner_43"}
    assert runner["categories"] == ["sneakers"]


async def test_get_product_returns_variants_and_media(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        product = await tools.call("get_product", product_id="prod_boot")

    assert product["variants"][0]["variant_id"] == "var_boot_42"
    assert product["variants"][0]["price"]["amount"] == 34_900
    assert product["media"] == ["https://shop.example/images/prod_boot.jpg"]


async def test_a_merchant_that_has_not_approved_the_agent_is_reported(harness, shopper):
    harness.merchant.approved_profiles.clear()

    async with harness.mcp(shopper.token) as tools:
        result = await tools.call("search_products", query="ჩექმა")

    assert result["error"]["code"] == "merchant_not_approved"


async def test_a_rate_limited_search_waits_for_retry_after_and_succeeds(harness, shopper):
    harness.merchant.rate_limit_next = 1
    harness.merchant.retry_after = 0

    async with harness.mcp(shopper.token) as tools:
        result = await tools.call("search_products", query="წინდები")

    assert [p["product_id"] for p in result["products"]] == ["prod_socks"]


async def test_a_forged_merchant_signature_discards_the_answer(harness, shopper):
    harness.merchant.forge_next = True

    async with harness.mcp(shopper.token) as tools:
        result = await tools.call("search_products", query="ჩექმა")

    assert result["error"]["code"] == "blocked"
    assert "products" not in result


async def test_shopping_context_gives_labels_only(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        context = await tools.call("get_shopping_context")

    assert context["addresses"] == [{"label": "home", "default": True}, {"label": "office", "default": False}]
    assert {"label": "ok", "default": True} in context["cards"]


async def test_tool_hints_instructions_and_app_only_accept(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        listed = {t.name: t for t in (await tools.client.list_tools()).tools}
        instructions = tools.client.instructions

    assert all(listed[n].annotations.read_only_hint for n in ("get_shopping_context", "search_products", "get_product", "get_purchase_status"))
    assert listed["propose_options"].meta["ui"]["resourceUri"] == "ui://gateway/offer.html"
    assert listed["accept_option"].meta["ui"]["visibility"] == ["app"]
    assert listed["reject_offer"].meta["ui"]["visibility"] == ["app"]
    assert {"purchase", "start_checkout", "update_checkout", "submit_brief"}.isdisjoint(listed)
    assert "ქართულად" in instructions and "Never buy on a vague request" in instructions
