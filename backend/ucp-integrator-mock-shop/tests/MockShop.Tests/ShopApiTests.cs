using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using UcpIntegrator.MockShop.Webhooks;

namespace UcpIntegrator.MockShop.Tests;

public sealed class ShopApiTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Phone = "+995555123456";

    private static readonly string[] Welcome = ["welcome10"];
    private static readonly string[] Unknown = ["NOPE"];

    [Fact]
    public async Task Api_RequiresTheKey()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/v1/products");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Catalog_SearchesInTheRequestedLanguageAndPages()
    {
        using var client = Client();

        var page = await client.GetFromJsonAsync<JsonObject>("/api/v1/products?q=saperavi&lang=ka");
        var paged = await client.GetFromJsonAsync<JsonObject>("/api/v1/products?per_page=2&page=2");

        page!["data"]![0]!["name"]!.GetValue<string>().Should().Be("საფერავი 2021");
        page["data"]![0]!["price"]!.GetValue<decimal>().Should().Be(34.50m);
        paged!["meta"]!["page"]!.GetValue<int>().Should().Be(2);
        paged["data"]!.AsArray().Should().HaveCount(2);
    }

    [Fact]
    public async Task Checkout_WithCashOnDelivery_PutsTheOrderOnHold()
    {
        using var client = Client();
        var cart = await ReadyCartAsync(client);

        var applied = await Send(client, HttpMethod.Post, $"/api/v1/carts/{cart}/coupons", new { codes = Welcome });
        applied!["totals"]!["discount"]!.GetValue<decimal>().Should().Be(1.30m);
        applied["totals"]!["total"]!.GetValue<decimal>().Should().Be(16.70m, "13.00 - 1.30 + 5.00 Tbilisi courier");

        var order = await Send(client, HttpMethod.Post, "/api/v1/orders", new { cart_token = cart });
        order!["status"]!.GetValue<string>().Should().Be("pending");
        order["customer_id"]!.GetValue<int>().Should().Be(501, "the buyer's phone matches a customer");

        var payment = await Send(client, HttpMethod.Post, $"/api/v1/orders/{order["id"]}/payments", new { method = "cod" });
        payment!["result"]!.GetValue<string>().Should().Be("success");
        payment["order_status"]!.GetValue<string>().Should().Be("on-hold");
    }

    [Fact]
    public async Task HostedCardPayment_RedirectsAndCompletesOnTheShopsPage()
    {
        using var client = Client();
        var order = await PlaceOrderAsync(client);

        var payment = await Send(client, HttpMethod.Post, $"/api/v1/orders/{order}/payments", new { method = "card", return_url = "https://agent.example/back" });
        payment!["result"]!.GetValue<string>().Should().Be("redirect");
        payment["redirect_url"]!.GetValue<string>().Should().Contain($"/pay/{order}?return_url=");

        using var page = await client.GetAsync($"/pay/{order}");
        (await page.Content.ReadAsStringAsync()).Should().Contain("Approve payment");

        using var noRedirects = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var approved = await noRedirects.PostAsync($"/pay/{order}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["outcome"] = "approve",
            ["return_url"] = "https://agent.example/back",
        }));
        approved.StatusCode.Should().Be(HttpStatusCode.Redirect);
        approved.Headers.Location!.ToString().Should().Be("https://agent.example/back");

        var paid = await client.GetFromJsonAsync<JsonObject>($"/api/v1/orders/{order}");
        paid!["status"]!.GetValue<string>().Should().Be("processing");
    }

    [Fact]
    public async Task WalletPayment_CanBeDeclinedAndRetried()
    {
        using var client = Client();
        var order = await PlaceOrderAsync(client);

        var declined = await Send(client, HttpMethod.Post, $"/api/v1/orders/{order}/payments", new { method = "wallet", token = "tok_declined" });
        var paid = await Send(client, HttpMethod.Post, $"/api/v1/orders/{order}/payments", new { method = "wallet", token = "tok_ok" });
        var retried = await Send(client, HttpMethod.Post, $"/api/v1/orders/{order}/payments", new { method = "wallet", token = "tok_ok" });

        declined!["result"]!.GetValue<string>().Should().Be("failure");
        paid!["result"]!.GetValue<string>().Should().Be("success");
        retried!["transaction_id"]!.GetValue<string>().Should().Be(paid["transaction_id"]!.GetValue<string>(), "paying twice is answered, not charged twice");
    }

    [Fact]
    public async Task SavedCard_PaysForTheCustomersOwnOrders()
    {
        using var client = Client();
        var order = await PlaceOrderAsync(client);
        var customer = await client.GetFromJsonAsync<JsonObject>($"/api/v1/customers?phone={Uri.EscapeDataString(Phone)}");
        var tokens = await client.GetFromJsonAsync<JsonObject>($"/api/v1/customers/{customer!["data"]![0]!["id"]}/payment-tokens");

        var paid = await Send(client, HttpMethod.Post, $"/api/v1/orders/{order}/payments/saved", new { token_id = tokens!["tokens"]![0]!["id"]!.GetValue<string>() });
        using var foreign = await client.PostAsJsonAsync($"/api/v1/orders/{order}/payments/saved", new { token_id = "pm_someone_else" });

        paid!["order_status"]!.GetValue<string>().Should().Be("processing");
        foreign.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Errors_UseTheShopsOwnCodes()
    {
        using var client = Client();
        var cart = await CartAsync(client);

        using var outOfStock = await client.PutAsJsonAsync($"/api/v1/carts/{cart}/items", new { items = new[] { new { product_id = 105, quantity = 1 } } });
        using var badCoupon = await client.PostAsJsonAsync($"/api/v1/carts/{cart}/coupons", new { codes = Unknown });
        using var emptyOrder = await client.PostAsJsonAsync("/api/v1/orders", new { cart_token = cart });
        using var unknownCart = await client.GetAsync("/api/v1/carts/c_missing");

        outOfStock.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await outOfStock.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>().Should().Be("insufficient_stock");
        (await badCoupon.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>().Should().Be("invalid_coupon");
        (await emptyOrder.Content.ReadFromJsonAsync<JsonObject>())!["code"]!.GetValue<string>().Should().Be("empty_cart");
        unknownCart.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cancelling_RestoresStockAndIsRecordedAsAChange()
    {
        using var client = Client();
        var before = await StockAsync(client, 103);
        var order = await PlaceOrderAsync(client);
        (await StockAsync(client, 103)).Should().Be(before - 2);

        var cancelled = await Send(client, HttpMethod.Post, $"/api/v1/orders/{order}/cancel", null);
        var changes = await client.GetFromJsonAsync<JsonObject>("/api/v1/orders/changes?since=0");

        cancelled!["status"]!.GetValue<string>().Should().Be("cancelled");
        (await StockAsync(client, 103)).Should().Be(before);
        changes!["changes"]!.AsArray().Where(c => c!["order_id"]!.GetValue<int>() == order).Select(c => (string)c!["status"]!)
            .Should().Equal("pending", "cancelled");
    }

    [Fact]
    public void WebhookSignature_IsHmacSha256OfTheTimestampAndTheBody() =>
        WebhookDispatcher.Sign("secret", "1796650000", """{"order_id":1}""").Should().Be("sha256=e81a2362b9637444e970bd41c3eb7f79dde4c0b820294472fa9ff1ea920fa924");

    private HttpClient Client()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "mock-shop-dev-key");
        return client;
    }

    private static async Task<string> CartAsync(HttpClient client) =>
        (await Send(client, HttpMethod.Post, "/api/v1/carts", new { currency = "GEL" }))!["token"]!.GetValue<string>();

    /// <summary>Two churchkhela (13.00 GEL) to a Tbilisi address, buyer known by phone, courier chosen.</summary>
    private static async Task<string> ReadyCartAsync(HttpClient client)
    {
        var cart = await CartAsync(client);
        await Send(client, HttpMethod.Put, $"/api/v1/carts/{cart}/items", new { items = new[] { new { product_id = 103, quantity = 2 } } });
        await Send(client, HttpMethod.Put, $"/api/v1/carts/{cart}/customer", new { name = "Nino Beridze", phone = Phone });
        await Send(client, HttpMethod.Put, $"/api/v1/carts/{cart}/shipping-address", new { name = "Nino", address1 = "12 Rustaveli Ave", city = "Tbilisi", country = "GE" });
        var methods = await client.GetFromJsonAsync<JsonObject>($"/api/v1/carts/{cart}/shipping-methods");
        await Send(client, HttpMethod.Put, $"/api/v1/carts/{cart}/shipping-method", new { method_id = methods!["methods"]![0]!["id"]!.GetValue<string>() });
        return cart;
    }

    private static async Task<int> PlaceOrderAsync(HttpClient client)
    {
        var cart = await ReadyCartAsync(client);
        return (await Send(client, HttpMethod.Post, "/api/v1/orders", new { cart_token = cart }))!["id"]!.GetValue<int>();
    }

    private static async Task<int> StockAsync(HttpClient client, int productId) =>
        (await client.GetFromJsonAsync<JsonObject>($"/api/v1/products/batch?ids={productId}"))!["data"]![0]!["stock"]!.GetValue<int>();

    private static async Task<JsonObject?> Send(HttpClient client, HttpMethod method, string path, object? body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await client.SendAsync(request);
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonObject>();
    }
}
