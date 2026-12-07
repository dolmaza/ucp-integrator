using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Orders;
using UcpIntegrator.Domain.Webhooks;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>The order capability, the platform's order webhooks and the delivery console (PLAN Phase 6).</summary>
[Collection(UcpApiTestGroup.Name)]
public sealed class OrderTests(UcpApiFactory factory)
{
    private const string Checkouts = "/ucp/v1/checkout-sessions";
    private const string Product = "104";
    private const string PlatformWebhookSecret = "e2e-platform-webhook-secret";

    [Fact]
    public async Task ACompletedCheckout_IsReadableAsAnOrder_ByTheAgentThatPlacedIt()
    {
        using var agent = factory.CreateAgentClient();
        var (checkoutId, orderId) = await CompletedOrderAsync(agent);

        var (response, order) = await agent.GetJsonAsync($"/ucp/v1/orders/{orderId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK, order.ToJsonString());
        order.ShouldConform(UcpSchemas.Order);
        order["id"].Str().Should().Be(orderId);
        order["checkout_id"].Str().Should().Be(checkoutId);
        order["line_items"]!.AsArray().Should().ContainSingle().Which!["status"].Str().Should().Be("processing");
        order["fulfillment"]!["expectations"]![0]!["method_type"].Str().Should().Be("shipping");
        order["ucp"]!["capabilities"]!.AsObject().Should().ContainKey("dev.ucp.shopping.order");
    }

    [Fact]
    public async Task AnotherAgent_CannotReadTheOrder()
    {
        using var agent = factory.CreateAgentClient();
        var (_, orderId) = await CompletedOrderAsync(agent);
        using var stranger = factory.CreateAgentClient(AgentProfiles.OtherOrders);

        var (_, body) = await stranger.GetJsonAsync($"/ucp/v1/orders/{orderId}");

        body.ShouldConform(UcpSchemas.ErrorResponse);
        body["messages"]![0]!["code"].Str().Should().Be("not_found", body.ToJsonString());
        body.ContainsKey("line_items").Should().BeFalse();
    }

    [Fact]
    public async Task AShippedOrder_ReportsItsShipmentAndTracking()
    {
        using var agent = factory.CreateAgentClient();
        var (_, orderId) = await CompletedOrderAsync(agent);
        using var shop = factory.CreateMockShopClient();
        (await shop.PostAsJsonAsync($"/api/v1/orders/{orderId}/ship", new { carrier = "DHL", tracking_number = "TRK-E2E" })).EnsureSuccessStatusCode();

        var (_, order) = await agent.GetJsonAsync($"/ucp/v1/orders/{orderId}");

        order.ShouldConform(UcpSchemas.Order);
        var shipped = order["fulfillment"]!["events"]!.AsArray().Should().ContainSingle().Subject!;
        shipped["type"].Str().Should().Be("shipped");
        shipped["tracking_number"].Str().Should().Be("TRK-E2E");
        shipped["carrier"].Str().Should().Be("DHL");
        order["line_items"]![0]!["status"].Str().Should().Be("fulfilled");
    }

    [Fact]
    public async Task UndefinedOrderRoutes_AnswerNotOffered_RatherThanUnauthorized()
    {
        using var agent = factory.CreateAgentClient();

        (await agent.PutAsJsonAsync("/ucp/v1/orders/1", new { })).StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        (await agent.PostAsync("/testing/simulate-shipping/1", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await agent.GetAsync("/admin/webhooks/deliveries")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PlatformWebhook_IsAcceptedOnlyWithTheSharedSecretsSignature()
    {
        using var admin = await factory.CreateAdminClientAsync();
        (await admin.PutAsJsonAsync("/admin/secrets/platform-webhook-secret", new { value = PlatformWebhookSecret })).EnsureSuccessStatusCode();
        using var platform = factory.CreateClient();
        var body = """{"event":"order.updated","order_id":1001,"status":"shipped"}"""u8.ToArray();

        var now = Timestamp(TimeSpan.Zero);

        (await platform.SendAsync(Webhook(body, "sha256=" + new string('0', 64), now))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await platform.SendAsync(Webhook(body, signature: null, now))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await platform.SendAsync(Webhook("""{"order_id":1001}"""u8.ToArray(), Sign(body, now), now))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await platform.SendAsync(Webhook(body, Sign(body, now), now))).StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task PlatformWebhook_CapturedAndSentAgainLater_IsRefused()
    {
        // Security review L3: the signature covered the body only, so a captured webhook replayed for ever.
        using var admin = await factory.CreateAdminClientAsync();
        (await admin.PutAsJsonAsync("/admin/secrets/platform-webhook-secret", new { value = PlatformWebhookSecret })).EnsureSuccessStatusCode();
        using var platform = factory.CreateClient();
        var body = """{"event":"order.updated","order_id":1001,"status":"shipped"}"""u8.ToArray();
        var old = Timestamp(TimeSpan.FromMinutes(-6));
        var now = Timestamp(TimeSpan.Zero);

        // Correctly signed, but too long ago.
        (await platform.SendAsync(Webhook(body, Sign(body, old), old))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        // The old signature with a fresh timestamp: the timestamp is part of what was signed.
        (await platform.SendAsync(Webhook(body, Sign(body, old), now))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        // Signed over the body alone, as before.
        (await platform.SendAsync(Webhook(body, LegacySign(body), now))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await platform.SendAsync(Webhook(body, LegacySign(body), timestamp: null))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await platform.SendAsync(Webhook(body, Sign(body, "soon"), "soon"))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await platform.SendAsync(Webhook(body, Sign(body, now), now))).StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task PlatformWebhook_RefusesAnOversizedBody_EvenWithoutADeclaredLength()
    {
        using var platform = factory.CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Post, "/platform/webhooks/orders") { Content = new UnknownLengthContent(new byte[300 * 1024]) };
        request.Content.Headers.ContentType = new("application/json");

        (await platform.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task ADeadLetter_IsListedAndCanBeReplayedOnce()
    {
        var deliveryId = await DeadLetterAsync();
        using var admin = await factory.CreateAdminClientAsync();

        var page = await admin.GetFromJsonAsync<JsonObject>("/admin/webhooks/deliveries?status=dead_lettered");
        page!["items"]!.AsArray().Select(i => i!["id"].Str()).Should().Contain(deliveryId.ToString());
        page["counts"]!["dead_lettered"]!.GetValue<int>().Should().BePositive();
        var one = await admin.GetFromJsonAsync<JsonObject>($"/admin/webhooks/deliveries/{deliveryId}");
        one!["status"].Str().Should().Be("dead_lettered");
        one["lastStatusCode"]!.GetValue<int>().Should().Be(500);

        using var replayed = await admin.PostAsync($"/admin/webhooks/deliveries/{deliveryId}/replay", null);
        replayed.StatusCode.Should().Be(HttpStatusCode.OK, await replayed.Content.ReadAsStringAsync());
        (await replayed.Content.ReadFromJsonAsync<JsonObject>())!["status"].Str().Should().Be("pending");

        (await admin.PostAsync($"/admin/webhooks/deliveries/{deliveryId}/replay", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.PostAsync($"/admin/webhooks/deliveries/{Guid.NewGuid()}/replay", null)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await admin.GetAsync("/admin/webhooks/deliveries?status=lost")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private async Task<Guid> DeadLetterAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var order = Order.Place(new CheckoutCompleted(
            CheckoutSessionId.New(), $"e2e-{Guid.NewGuid():N}", factory.Agents.UrlOf(AgentProfiles.Full), "GEL", 100, null, null, now));
        var delivery = WebhookDelivery.Schedule(order, "https://agent.example/hooks", now, TimeSpan.Zero);
        delivery.Failed(500, "The endpoint answered HTTP 500.", new WebhookRetryPolicy([]), now);
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IOrderRepository>().Add(order);
        scope.ServiceProvider.GetRequiredService<IWebhookDeliveryRepository>().Add(delivery);
        (await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(WebhookErrors.ChangedConcurrently, default))
            .IsSuccess.Should().BeTrue();
        return delivery.Id.Value;
    }

    private static string Timestamp(TimeSpan offset) =>
        DateTimeOffset.UtcNow.Add(offset).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static HttpRequestMessage Webhook(byte[] body, string? signature, string? timestamp)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/platform/webhooks/orders") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        if (signature is not null)
        {
            request.Headers.Add("X-Shop-Signature", signature);
        }

        if (timestamp is not null)
        {
            request.Headers.Add("X-Shop-Timestamp", timestamp);
        }

        return request;
    }

    private static string Sign(byte[] body, string timestamp) =>
        LegacySign([.. Encoding.ASCII.GetBytes(timestamp + "."), .. body]);

    private static string LegacySign(byte[] body) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(PlatformWebhookSecret), body));

    private static async Task<(string CheckoutId, string OrderId)> CompletedOrderAsync(HttpClient agent)
    {
        var lines = new { line_items = new[] { new { item = new { id = Product }, quantity = 1 } }, buyer = new { email = "nino@example.ge" } };
        var (_, created) = await agent.PostJsonAsync(Checkouts, lines, Key());
        var id = created["id"].Str();
        var (_, ready) = await agent.PutJsonAsync($"{Checkouts}/{id}", new
        {
            lines.line_items,
            lines.buyer,
            fulfillment = new
            {
                methods = new[]
                {
                    new
                    {
                        type = "shipping",
                        destinations = new[] { new { street_address = "12 Rustaveli Ave", address_locality = "Tbilisi", address_country = "GE", first_name = "Nino", last_name = "Beridze" } },
                        groups = new[] { new { selected_option_id = "courier-tbilisi" } },
                    },
                },
            },
        }, Key());
        ready["status"].Str().Should().Be("ready_for_complete", ready.ToJsonString());
        var payment = new JsonObject
        {
            ["payment"] = new JsonObject
            {
                ["instruments"] = new JsonArray(new JsonObject
                {
                    ["id"] = "instr_1", ["handler_id"] = "cash_on_delivery", ["type"] = "cash_on_delivery",
                }),
            },
            ["risk_signals"] = new JsonObject(),
        };
        var (response, completed) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", payment, Key());
        response.StatusCode.Should().Be(HttpStatusCode.OK, completed.ToJsonString());
        return (id, completed["order"]!["id"].Str());
    }

    private static string Key() => Guid.NewGuid().ToString();

    /// <summary>A body sent chunked, as a platform may: no Content-Length to check up front.</summary>
    private sealed class UnknownLengthContent(byte[] body) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context) => stream.WriteAsync(body).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
