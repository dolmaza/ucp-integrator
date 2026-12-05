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
}
