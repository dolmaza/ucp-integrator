using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ap2;

namespace UcpIntegrator.Application.UnitTests.Ap2;

public sealed class CheckoutTermsTests
{
    private static JsonObject Checkout(long price = 3450, string status = "ready_for_complete") => JsonNode.Parse($$"""
        {
          "id": "chk_1", "status": "{{status}}", "currency": "GEL",
          "line_items": [{ "id": "li_1", "item": { "id": "101", "title": "Saperavi", "price": {{price}} }, "quantity": 1,
                           "totals": [{ "type": "subtotal", "amount": {{price}} }] }],
          "totals": [{ "type": "subtotal", "amount": {{price}} }, { "type": "total", "amount": {{price}} }],
          "messages": [{ "type": "info", "content": "hello" }]
        }
        """)!.AsObject();

    [Fact]
    public void SameTerms_WithOtherStatusAndMessages_Match() =>
        CheckoutTerms.Difference(Checkout(), Checkout(status: "requires_escalation")).Should().BeNull();

    [Fact]
    public void APriceDrift_IsADifference() =>
        CheckoutTerms.Difference(Checkout(), Checkout(price: 3500)).Should().Contain("prices");

    [Fact]
    public void AnotherCheckout_IsADifference()
    {
        var other = Checkout();
        other["id"] = "chk_2";

        CheckoutTerms.Difference(Checkout(), other).Should().Contain("different checkout");
    }

    private static JsonObject Delivered(string city = "Tbilisi", string selectedOption = "standard", string buyer = "nino@example.ge", string code = "WINE10")
    {
        var checkout = Checkout();
        checkout["buyer"] = new JsonObject { ["email"] = buyer };
        checkout["links"] = new JsonArray(new JsonObject { ["type"] = "terms_of_service", ["url"] = "https://shop.test/terms" });
        checkout["discounts"] = new JsonObject { ["codes"] = new JsonArray(code) };
        checkout["fulfillment"] = JsonNode.Parse($$"""
            {
              "methods": [{
                "id": "shipping_1", "type": "shipping", "line_item_ids": ["li_1"],
                "destinations": [{ "id": "dest_1", "address_locality": "{{city}}", "street_address": "Rustaveli 1" }],
                "selected_destination_id": "dest_1",
                "groups": [{ "id": "group_1", "line_item_ids": ["li_1"], "selected_option_id": "{{selectedOption}}",
                             "options": [{ "id": "standard", "title": "Standard", "totals": [{ "type": "total", "amount": 500 }] },
                                         { "id": "express", "title": "Express", "totals": [{ "type": "total", "amount": 1500 }] }] }]
              }],
              "available_methods": [{ "type": "shipping", "line_item_ids": ["li_1"] }]
            }
            """);
        return checkout;
    }

    [Fact]
    public void TheSameDeliveredCheckout_Matches() => CheckoutTerms.Difference(Delivered(), Delivered()).Should().BeNull();

    [Fact]
    public void AnotherAddress_IsADifference() =>
        // Security review H3: the address was not compared, so a mandate approved for one address completed a checkout shipped to another.
        CheckoutTerms.Difference(Delivered(), Delivered(city: "Batumi")).Should().Contain("delivered");

    [Fact]
    public void AnotherDeliveryOption_IsADifference() =>
        CheckoutTerms.Difference(Delivered(), Delivered(selectedOption: "express")).Should().Contain("delivered");

    [Fact]
    public void AnotherBuyer_IsADifference() =>
        CheckoutTerms.Difference(Delivered(), Delivered(buyer: "other@example.ge")).Should().Contain("buyer");

    [Fact]
    public void AnotherDiscountCode_IsADifference() =>
        CheckoutTerms.Difference(Delivered(), Delivered(code: "OTHER")).Should().Contain("discounts");

    [Fact]
    public void ChangedLegalLinks_AreADifference()
    {
        var current = Delivered();
        current["links"]![0]!["url"] = "https://shop.test/terms-v2";

        CheckoutTerms.Difference(Delivered(), current).Should().Contain("`links`");
    }

    [Fact]
    public void AMemberThisCodeDoesNotKnow_IsComparedToo()
    {
        var current = Delivered();
        current["gift_message"] = "Happy birthday";

        CheckoutTerms.Difference(Delivered(), current).Should().Contain("`gift_message`");
        CheckoutTerms.Difference(current, Delivered()).Should().Contain("`gift_message`");
    }

    [Fact]
    public void AChangedItemTitle_IsADifference()
    {
        var current = Checkout();
        current["line_items"]![0]!["item"]!["title"] = "Rkatsiteli";

        CheckoutTerms.Difference(Checkout(), current).Should().Contain("items");
    }

    [Fact]
    public void OffersTheBuyerDidNotChoose_AndSessionState_AreNotTerms()
    {
        var current = Delivered();
        var method = current["fulfillment"]!["methods"]![0]!;
        method["destinations"]!.AsArray().Add(new JsonObject { ["id"] = "saved_1", ["address_locality"] = "Kutaisi" });
        method["groups"]![0]!["options"]!.AsArray().Add(new JsonObject { ["id"] = "pickup", ["title"] = "Pickup" });
        current["fulfillment"]!["available_methods"]!.AsArray().Add(new JsonObject { ["type"] = "pickup" });
        current["status"] = "completed";
        current["expires_at"] = "2027-01-01T00:00:00Z";
        current["continue_url"] = "https://shop.test/pay";
        current["order"] = new JsonObject { ["id"] = "o_1" };
        current["ucp"] = new JsonObject { ["version"] = "next" };
        current["ap2"] = new JsonObject { ["merchant_authorization"] = "a..b" };

        CheckoutTerms.Difference(Delivered(), current).Should().BeNull();
    }

    [Fact]
    public void TotalsListedInAnotherOrder_OrWrittenAsAnotherNumberForm_Match()
    {
        var current = JsonNode.Parse(Checkout().ToJsonString().Replace("3450", "3450.0", StringComparison.Ordinal))!.AsObject();
        var totals = current["totals"]!.AsArray();
        var first = totals[0]!.DeepClone();
        totals.RemoveAt(0);
        totals.Add(first);

        CheckoutTerms.Difference(Checkout(), current).Should().BeNull();
    }
}
