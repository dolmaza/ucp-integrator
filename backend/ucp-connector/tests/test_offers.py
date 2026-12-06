"""Seam 1: offers and the Accept card's tools, end to end against the fake merchant."""

import json

import pytest

from conftest import HOME, OFFICE, add_shopper, offer

pytestmark = pytest.mark.anyio


async def test_options_are_prepared_with_cheapest_delivery_and_shown_without_personal_data(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, tokens = await offer(tools, [("var_runner_42", 1), ("var_runner_43", 2)], address_label="office")

    assert [o["total"]["amount"] for o in shown["options"]] == [18_900 + 500, 2 * 18_900 + 500]
    assert shown["options"][0]["checkout"]["selected_fulfillment_option_id"] == "ship_standard"
    assert (shown["address_label"], shown["card_label"]) == ("office", "ok")
    assert set(tokens) == {1, 2}
    sent = harness.checkout_payloads()
    assert all(p["buyer"]["email"] == shopper.email for p in sent if "buyer" in p)
    assert any(p["fulfillment"]["methods"][0]["destinations"][0]["street_address"] == OFFICE["street_address"] for p in sent)


@pytest.mark.parametrize(("labels", "code"), [({"address_label": "dacha"}, "unknown_address_label"), ({"card_label": "amex"}, "unknown_card_label")])
async def test_unknown_labels_are_refused(harness, shopper, labels, code):
    async with harness.mcp(shopper.token) as tools:
        result, _ = await offer(tools, [("var_runner_42", 1)], **labels)

    assert result["error"]["code"] == code
    assert harness.checkout_payloads() == []


async def test_an_item_that_never_came_from_a_merchant_response_is_refused(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        result = await tools.call("propose_options", options=[{"item_id": "var_boot_42", "quantity": 1, "why": "x"}])

    assert result["error"]["code"] == "unknown_id"
    assert harness.checkout_payloads() == []


def complete_requests(harness) -> list[dict]:
    return [r for r in harness.merchant.requests if r["path"].endswith("/complete")]


async def test_accept_completes_at_the_merchant_with_the_cards_token_and_cancels_the_others(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, tokens = await offer(tools, [("var_runner_42", 1), ("var_runner_43", 1)])
        accepted, _ = await tools.offer("accept_option", offer_id=shown["offer_id"], option=2, accept_token=tokens[2])
        status = await tools.call("get_purchase_status", purchase_id=accepted["offer"]["purchase"]["purchase_id"])

    assert accepted["outcome"] == "paid"
    assert accepted["offer"]["purchase"]["order"]["label"] == "GE-1000"
    assert (status["status"], status["total"]["amount"]) == ("paid", 19_400)
    assert status["order"]["permalink_url"] == "https://shop.example/orders/1000"
    assert status["order"]["line_items"][0]["status"] == "processing"
    assert sorted(harness.checkouts().values()) == ["canceled", "completed"]
    [request] = complete_requests(harness)
    [instrument] = json.loads(request["body"])["payment"]["instruments"]
    assert (instrument["handler_id"], instrument["type"], instrument["credential"]["type"]) == ("wallet", "card", "token")
    assert request["headers"]["idempotency-key"] == accepted["offer"]["purchase"]["purchase_id"]
    assert harness.merchant.orders["1000"]["token"] == harness.app.state.vault.card_token(shopper.user_id, "ok")[1]


async def test_accept_without_the_cards_token_is_refused(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, _ = await offer(tools, [("var_runner_42", 1)])
        result = await tools.call("accept_option", offer_id=shown["offer_id"], option=1, accept_token="guessed-by-the-model")

    assert result["error"]["code"] == "bad_accept_token"
    assert complete_requests(harness) == []


async def test_a_client_without_mcp_apps_gets_a_platform_link_and_no_tokens(harness, shopper):
    async with harness.mcp(shopper.token, apps=False) as tools:
        shown, tokens = await offer(tools, [("var_runner_42", 1)])

    assert tokens == {}
    assert shown["accept_here"] == f"https://gateway.test/offers/{shown['offer_id']}"


async def test_accepting_twice_places_one_order(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, tokens = await offer(tools, [("var_runner_42", 1)])
        first = await tools.call("accept_option", offer_id=shown["offer_id"], option=1, accept_token=tokens[1])
        second = await tools.call("accept_option", offer_id=shown["offer_id"], option=1, accept_token=tokens[1])

    assert first["outcome"] == "paid"
    assert second["outcome"] == "already_accepted"
    assert len(harness.merchant.orders) == 1


async def test_a_price_change_before_accept_charges_nothing_and_reissues_the_option(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, tokens = await offer(tools, [("var_runner_42", 1)])
        harness.merchant.set_price("var_runner_42", 19_900)
        changed, new_tokens = await tools.offer("accept_option", offer_id=shown["offer_id"], option=1, accept_token=tokens[1])
        paid = await tools.call("accept_option", offer_id=shown["offer_id"], option=1, accept_token=new_tokens[1])

    assert changed["outcome"] == "changed"
    assert changed["offer"]["options"][0]["total"]["amount"] == 19_900 + 500
    assert new_tokens[1] != tokens[1]
    assert paid["outcome"] == "paid"
    assert len(complete_requests(harness)) == 1


async def test_a_declined_card_reports_the_reason_and_keeps_the_offer_open(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, tokens = await offer(tools, [("var_runner_42", 1)], card_label="declines")
        declined, retry = await tools.offer("accept_option", offer_id=shown["offer_id"], option=1, accept_token=tokens[1])

    assert declined["outcome"] == "declined"
    assert declined["offer"]["purchase"]["reason"] == "The payment was declined: The card was declined."
    assert declined["offer"]["status"] == "pending"
    assert set(retry) == {1}
    assert harness.merchant.orders == {}


async def test_after_a_decline_a_new_offer_with_another_card_pays(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        first, tokens = await offer(tools, [("var_runner_42", 1)], card_label="declines")
        await tools.call("accept_option", offer_id=first["offer_id"], option=1, accept_token=tokens[1])
        second, tokens = await offer(tools, [("var_runner_42", 1)], card_label="ok")
        paid = await tools.call("accept_option", offer_id=second["offer_id"], option=1, accept_token=tokens[1])

    assert paid["outcome"] == "paid"
    assert len(harness.merchant.orders) == 1


async def test_a_store_payment_page_is_returned_as_the_link_to_finish_paying(harness, shopper):
    harness.merchant.escalate_next = True
    async with harness.mcp(shopper.token) as tools:
        shown, tokens = await offer(tools, [("var_runner_42", 1)])
        result = await tools.call("accept_option", offer_id=shown["offer_id"], option=1, accept_token=tokens[1])

    assert result["outcome"] == "requires_action"
    assert result["offer"]["purchase"]["continue_url"].startswith("https://shop.example/pay/")


async def test_an_option_is_dropped_when_the_store_takes_no_wallet_token(harness, shopper):
    harness.merchant.wallet = False
    async with harness.mcp(shopper.token) as tools:
        shown, _ = await offer(tools, [("var_runner_42", 1)])

    assert shown["offer"] is None
    assert shown["dropped"] == [{"option": 1, "item_id": "var_runner_42", "reason": "no_wallet_payment"}]
    assert set(harness.checkouts().values()) == {"canceled"}


async def test_reject_cancels_every_checkout(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, _ = await offer(tools, [("var_runner_42", 1), ("var_runner_43", 1)])
        rejected = await tools.call("reject_offer", offer_id=shown["offer_id"])

    assert rejected["status"] == "rejected"
    assert set(harness.checkouts().values()) == {"canceled"}


async def test_another_users_offer_is_refused(harness, shopper):
    other = add_shopper(harness, email="giorgi@example.ge")
    async with harness.mcp(other.token) as tools:
        theirs, tokens = await offer(tools, [("var_runner_42", 1)])

    async with harness.mcp(shopper.token) as tools:
        result = await tools.call("accept_option", offer_id=theirs["offer_id"], option=1, accept_token=tokens[1])

    assert result["error"]["code"] == "unknown_id"


async def test_the_home_address_never_reaches_tool_results(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, _ = await offer(tools, [("var_runner_42", 1)])

    assert HOME["street_address"] not in str(shown)


async def test_the_order_status_carries_no_delivery_address(harness, shopper):
    async with harness.mcp(shopper.token) as tools:
        shown, tokens = await offer(tools, [("var_runner_42", 1)])
        accepted = await tools.call("accept_option", offer_id=shown["offer_id"], option=1, accept_token=tokens[1])
        status = await tools.call("get_purchase_status", purchase_id=accepted["offer"]["purchase"]["purchase_id"])

    assert status["order"]["order_id"] == "1000"
    assert HOME["street_address"] not in json.dumps(status, ensure_ascii=False)
