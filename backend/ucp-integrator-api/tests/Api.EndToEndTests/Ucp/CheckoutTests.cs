using System.Net;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

[Collection(UcpApiTestGroup.Name)]
public sealed class CheckoutTests(UcpApiFactory factory)
{
    private const string Checkouts = "/ucp/v1/checkout-sessions";

    private static readonly object TbilisiAddress = new
    {
        street_address = "12 Rustaveli Ave",
        address_locality = "Tbilisi",
        address_country = "GE",
        first_name = "Nino",
        last_name = "Beridze",
        phone_number = "+995555123456",
        district = "Mtatsminda",
    };

    [Fact]
    public async Task Checkout_GoesFromIncompleteToReadyAndIsCanceled()
    {
        using var agent = factory.CreateAgentClient();

        // Create: the lines are priced by the store; nothing about delivery is known yet.
        var (created, checkout) = await agent.PostJsonAsync(Checkouts, Body(buyer: new { email = "nino@example.ge" }));
        created.StatusCode.Should().Be(HttpStatusCode.Created, checkout.ToJsonString());
        created.Headers.Location!.ToString().Should().Be($"{Checkouts}/{checkout["id"].Str()}");
        Conform(checkout);
        checkout["status"].Str().Should().Be("incomplete");
        checkout.Total("subtotal").Should().Be(6900);
        checkout["messages"]!.AsArray().Should().Contain(m => m!["path"].Str() == "$.fulfillment.methods[0].destinations");

        // Address: the store quotes its delivery options for it.
        var id = checkout["id"].Str();
        var (addressed, withAddress) = await agent.PutJsonAsync($"{Checkouts}/{id}", Body(
            buyer: new { email = "nino@example.ge" }, fulfillment: Fulfillment(destination: TbilisiAddress)));
        addressed.StatusCode.Should().Be(HttpStatusCode.OK, withAddress.ToJsonString());
        Conform(withAddress);
        var options = withAddress["fulfillment"]!["methods"]![0]!["groups"]![0]!["options"]!.AsArray();
        options.Select(o => o!["id"].Str()).Should().Contain("courier-tbilisi");
        withAddress["fulfillment"]!["methods"]![0]!["destinations"]![0]!["district"].Str().Should().Be("Mtatsminda");

        // Option and discount codes: one valid, one not.
        var (selected, ready) = await agent.PutJsonAsync($"{Checkouts}/{id}", Body(
            buyer: new { email = "nino@example.ge" },
            fulfillment: Fulfillment(destination: TbilisiAddress, option: "courier-tbilisi"),
            codes: ["WELCOME10", "NOPE"]));
        selected.StatusCode.Should().Be(HttpStatusCode.OK, ready.ToJsonString());
        Conform(ready);
        ready["status"].Str().Should().Be("ready_for_complete", ready.ToJsonString());
        ready.Total("fulfillment").Should().Be(500);
        ready.Total("discount").Should().BeNegative();
        ready["discounts"]!["applied"]!.AsArray().Select(d => d!["code"].Str()).Should().Equal("WELCOME10");
        ready["messages"]!.AsArray().Should().ContainSingle(m => m!["code"].Str() == "discount_code_invalid");

        // Read-through: the same state comes back from the store.
        var (_, read) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        read["status"].Str().Should().Be("ready_for_complete");
        read.Total("total").Should().Be(ready.Total("total"));

        // Cancel, twice: both answer the canceled checkout; changing it afterwards is refused in band.
        var (canceled, cancelBody) = await agent.PostJsonAsync($"{Checkouts}/{id}/cancel");
        canceled.StatusCode.Should().Be(HttpStatusCode.OK);
        cancelBody["status"].Str().Should().Be("canceled");
        (await agent.PostJsonAsync($"{Checkouts}/{id}/cancel")).Body["status"].Str().Should().Be("canceled");
        var (_, refused) = await agent.PutJsonAsync($"{Checkouts}/{id}", Body());
        refused["messages"]!.AsArray().Should().Contain(m => m!["path"].Str() == "$.status" && m["code"].Str() == "already_canceled");
    }

    [Fact]
    public async Task Checkout_WhenEveryItemIsOutOfStock_IsRefusedWithoutASession()
    {
        using var agent = factory.CreateAgentClient();

        var (response, body) = await agent.PostJsonAsync(Checkouts, new { line_items = new[] { new { item = new { id = "105" }, quantity = 1 } } });

        response.StatusCode.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.ShouldConform(UcpSchemas.ErrorResponse);
        body["ucp"]!["status"].Str().Should().Be("error");
        body.ContainsKey("id").Should().BeFalse();
        body["messages"]![0]!["code"].Str().Should().Be("out_of_stock");
    }

    [Fact]
    public async Task Checkout_OfAnotherAgent_IsNotFound()
    {
        using var owner = factory.CreateAgentClient();
        using var stranger = factory.CreateAgentClient(AgentProfiles.NoExtensions);
        var (_, checkout) = await owner.PostJsonAsync(Checkouts, Body());

        var (response, body) = await stranger.GetJsonAsync($"{Checkouts}/{checkout["id"].Str()}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body["messages"]![0]!["code"].Str().Should().Be("not_found");
    }

    [Fact]
    public async Task Checkout_WithoutNegotiatedFulfillment_EscalatesToTheBuyer()
    {
        using var agent = factory.CreateAgentClient(AgentProfiles.NoExtensions);

        var (response, checkout) = await agent.PostJsonAsync(Checkouts, Body(buyer: new { email = "nino@example.ge" }));

        response.StatusCode.Should().Be(HttpStatusCode.Created, checkout.ToJsonString());
        checkout.ShouldConform(UcpSchemas.Checkout);
        checkout["status"].Str().Should().Be("requires_escalation");
        checkout.ContainsKey("fulfillment").Should().BeFalse();
        checkout["ucp"]!["capabilities"]!.AsObject().Select(c => c.Key).Should().Equal("dev.ucp.shopping.checkout");
    }

    [Fact]
    public async Task Create_RetriedWithTheSameIdempotencyKey_AnswersTheFirstResult()
    {
        using var agent = factory.CreateAgentClient();
        var key = Guid.NewGuid().ToString();

        var (first, firstBody) = await agent.PostJsonAsync(Checkouts, Body(), key);
        var (second, secondBody) = await agent.PostJsonAsync(Checkouts, Body(), key);
        var (conflict, conflictBody) = await agent.PostJsonAsync(Checkouts, Body(quantity: 3), key);

        first.StatusCode.Should().Be(HttpStatusCode.Created);
        second.StatusCode.Should().Be(HttpStatusCode.Created);
        secondBody["id"].Str().Should().Be(firstBody["id"].Str());
        conflict.StatusCode.Should().Be(HttpStatusCode.Conflict);
        conflictBody["code"].Str().Should().Be("idempotency_conflict");
    }

    [Fact]
    public async Task AStateChangingRequest_WithoutAnIdempotencyKey_IsRefused()
    {
        // The key is UCP's replay protection, and the contract requires it on create, update, complete and cancel.
        using var agent = factory.CreateAgentClient();
        var (_, checkout) = await agent.PostJsonAsync(Checkouts, Body());
        var id = checkout["id"].Str();

        var attempts = new[]
        {
            await agent.PostJsonAsync(Checkouts, Body(), UcpJsonClient.NoKey),
            await agent.PutJsonAsync($"{Checkouts}/{id}", Body(quantity: 5), UcpJsonClient.NoKey),
            await agent.PostJsonAsync($"{Checkouts}/{id}/complete", new { }, UcpJsonClient.NoKey),
            await agent.PostJsonAsync($"{Checkouts}/{id}/cancel", null, UcpJsonClient.NoKey),
            await agent.PostJsonAsync("/ucp/v1/carts", new { line_items = Array.Empty<object>() }, UcpJsonClient.NoKey),
        };

        foreach (var (response, body) in attempts)
        {
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, body.ToJsonString());
            body["code"].Str().Should().Be("invalid_request");
            body["content"].Str().Should().Contain("Idempotency-Key");
        }

        // Nothing ran: the checkout is as it was, and reads need no key.
        var (read, unchanged) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        unchanged["status"].Str().Should().NotBe("canceled");
        unchanged["line_items"]![0]!["quantity"]!.GetValue<int>().Should().Be(2);
    }

    [Fact]
    public async Task Create_WithAMalformedBody_IsAnInvalidRequest()
    {
        using var agent = factory.CreateAgentClient();

        var (response, body) = await agent.PostJsonAsync(Checkouts, JsonNode.Parse("""{ "line_items": [{ "item": { "id": "101" }, "quantity": "two" }] }"""));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        body["code"].Str().Should().Be("invalid_request");
    }

    internal static object Body(object? buyer = null, object? fulfillment = null, string[]? codes = null, int quantity = 2) => new
    {
        line_items = new[] { new { item = new { id = "101" }, quantity } },
        buyer,
        fulfillment,
        discounts = codes is null ? null : new { codes },
    };

    private static object Fulfillment(object destination, string? option = null) => new
    {
        methods = new[]
        {
            new
            {
                type = "shipping",
                destinations = new[] { destination },
                groups = option is null ? null : new[] { new { selected_option_id = option } },
            },
        },
    };

    private static void Conform(JsonObject checkout) =>
        checkout.ShouldConform(UcpSchemas.Checkout, UcpSchemas.CheckoutWithFulfillment, UcpSchemas.CheckoutWithDiscount);
}
