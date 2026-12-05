using System.Net;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

[Collection(UcpApiTestGroup.Name)]
public sealed class CartTests(UcpApiFactory factory)
{
    private const string Carts = "/ucp/v1/carts";

    [Fact]
    public async Task Cart_ConvertsToOneCheckoutAndIsGoneOnceCanceled()
    {
        using var agent = factory.CreateAgentClient();

        var (created, cart) = await agent.PostJsonAsync(Carts, new { line_items = new[] { new { item = new { id = "103" }, quantity = 3 } } });
        created.StatusCode.Should().Be(HttpStatusCode.Created, cart.ToJsonString());
        cart.ShouldConform(UcpSchemas.Cart);
        cart.Total("subtotal").Should().Be(1950);

        var cartId = cart["id"].Str();
        var (updated, changed) = await agent.PutJsonAsync($"{Carts}/{cartId}", new { line_items = new[] { new { item = new { id = "103" }, quantity = 1 } } });
        updated.StatusCode.Should().Be(HttpStatusCode.OK, changed.ToJsonString());
        changed.Total("subtotal").Should().Be(650);

        var (converted, checkout) = await agent.PostJsonAsync("/ucp/v1/checkout-sessions", new { cart_id = cartId, line_items = Array.Empty<object>() });
        converted.StatusCode.Should().Be(HttpStatusCode.Created, checkout.ToJsonString());
        checkout["line_items"]![0]!["quantity"]!.GetValue<int>().Should().Be(1);

        var (again, same) = await agent.PostJsonAsync("/ucp/v1/checkout-sessions", new { cart_id = cartId, line_items = Array.Empty<object>() });
        again.StatusCode.Should().Be(HttpStatusCode.OK);
        same["id"].Str().Should().Be(checkout["id"].Str());

        var (canceled, last) = await agent.PostJsonAsync($"{Carts}/{cartId}/cancel");
        canceled.StatusCode.Should().Be(HttpStatusCode.OK);
        last["id"].Str().Should().Be(cartId);

        var (_, gone) = await agent.GetJsonAsync($"{Carts}/{cartId}");
        gone.ShouldConform(UcpSchemas.ErrorResponse);
        gone["messages"]![0]!["code"].Str().Should().Be("not_found");
    }
}
