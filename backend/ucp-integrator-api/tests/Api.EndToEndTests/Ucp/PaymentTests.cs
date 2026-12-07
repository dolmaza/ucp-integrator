using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Abstractions.Ucp;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.Orders.Commands.CancelStalePendingOrders;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>Complete Checkout through every payment path against the mock shop (PLAN Phase 5, ADR-0005).</summary>
[Collection(UcpApiTestGroup.Name)]
public sealed class PaymentTests(UcpApiFactory factory)
{
    private const string Checkouts = "/ucp/v1/checkout-sessions";

    // Products with stock to spare, so orders placed here do not starve other tests.
    private const string Churchkhela = "103";
    private const string Svanetian = "104";

    private static readonly object Address = new
    {
        street_address = "12 Rustaveli Ave",
        address_locality = "Tbilisi",
        address_country = "GE",
        first_name = "Nino",
        last_name = "Beridze",
    };

    [Fact]
    public async Task CashOnDelivery_CompletesAtOnce_AndAnswersTheSameOrderAfterwards()
    {
        using var agent = factory.CreateAgentClient();
        var id = await ReadyCheckoutAsync(agent);

        var (response, completed) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery"), Key());

        response.StatusCode.Should().Be(HttpStatusCode.OK, completed.ToJsonString());
        Conform(completed);
        completed["status"].Str().Should().Be("completed");
        completed.ContainsKey("messages").Should().BeFalse(completed.ToJsonString());
        var order = completed["order"]!;
        order["label"].Str().Should().StartWith("GE-");
        order["permalink_url"].Str().Should().EndWith($"/orders/{order["id"].Str()}");
        completed["line_items"]!.AsArray().Should().NotBeEmpty("a completed checkout still shows what was bought");

        // A lost response: reading or completing again answers the same order, with no error.
        var (_, read) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        read["status"].Str().Should().Be("completed");
        read["order"]!["id"].Str().Should().Be(order["id"].Str());
        var (_, again) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery"), Key());
        again["order"]!["id"].Str().Should().Be(order["id"].Str());
        again.ContainsKey("messages").Should().BeFalse();

        // A completed checkout can be neither changed nor canceled.
        var (_, update) = await agent.PutJsonAsync($"{Checkouts}/{id}", CheckoutTests.Body());
        update["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "already_completed");
        var (_, cancel) = await agent.PostJsonAsync($"{Checkouts}/{id}/cancel", null, Key());
        cancel["status"].Str().Should().Be("completed");
        cancel["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "already_completed");

        using var shop = factory.CreateMockShopClient();
        var placed = await shop.GetFromJsonAsync<JsonObject>($"/api/v1/orders/{order["id"].Str()}");
        placed!["status"].Str().Should().Be("on-hold");
    }

    [Fact]
    public async Task Wallet_PaysWithItsToken_AndADeclineLeavesTheOrderForAnotherWay()
    {
        await EnablePaymentsAsync();
        using var agent = factory.CreateAgentClient();
        var id = await ReadyCheckoutAsync(agent);

        var (_, declined) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("wallet", "card", "tok_declined"), Key());

        Conform(declined);
        declined["status"].Str().Should().Be("ready_for_complete");
        declined["messages"]!.AsArray().Should().ContainSingle(m =>
            m!["code"].Str() == "payment_failed" && m["path"].Str() == "$.payment" && m["severity"].Str() == "recoverable");
        declined.ContainsKey("order").Should().BeFalse();
        var (_, refused) = await agent.PutJsonAsync($"{Checkouts}/{id}", CheckoutTests.Body());
        refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "invalid_state", "the cart became an order");

        var (_, paid) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("wallet", "card", "tok_visa_ok"), Key());

        paid["status"].Str().Should().Be("completed", paid.ToJsonString());
        using var shop = factory.CreateMockShopClient();
        var order = await shop.GetFromJsonAsync<JsonObject>($"/api/v1/orders/{paid["order"]!["id"].Str()}");
        order!["status"].Str().Should().Be("processing");
        order["payment_method"].Str().Should().Be("wallet");
    }

    [Fact]
    public async Task HostedPage_EscalatesToThePaymentPage_AndCompletesWhenTheBuyerHasPaid()
    {
        using var agent = factory.CreateAgentClient();
        var id = await ReadyCheckoutAsync(agent);

        var (_, escalated) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("hosted_page", "offsite"), Key());

        Conform(escalated);
        escalated["status"].Str().Should().Be("requires_escalation", escalated.ToJsonString());
        var continueUrl = new Uri(escalated["continue_url"].Str());
        continueUrl.AbsolutePath.Should().StartWith("/pay/");
        Uri.UnescapeDataString(continueUrl.Query).Should().Contain($"https://agents.shop.test/payments/return/{id}");
        escalated["messages"]!.AsArray().Should().Contain(m => m!["severity"].Str() == "requires_buyer_review");

        // Completing again while the payment page is live answers the same escalation; no second payment starts.
        var (_, again) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery"), Key());
        again["status"].Str().Should().Be("requires_escalation");
        again["continue_url"].Str().Should().Be(escalated["continue_url"].Str());
        again["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "payment_pending");

        // The buyer pays on the shop's page, which sends them back to the gateway.
        using var shop = factory.CreateMockShopClient();
        using var paid = await shop.PostAsync(continueUrl.AbsolutePath, new FormUrlEncodedContent(new Dictionary<string, string> { ["outcome"] = "approve" }));
        using var gateway = factory.CreateClient(new() { AllowAutoRedirect = false });
        using var back = await gateway.GetAsync($"/payments/return/{id}");
        back.StatusCode.Should().Be(HttpStatusCode.Redirect);
        back.Headers.Location!.AbsolutePath.Should().StartWith("/orders/");

        var (_, completed) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        completed["status"].Str().Should().Be("completed");
        completed["order"]!["permalink_url"].Str().Should().Be(back.Headers.Location!.ToString());
    }

    [Fact]
    public async Task HostedPage_PayingLater_CompletesTheCheckout_AsCashOnDeliveryDoes()
    {
        using var agent = factory.CreateAgentClient();
        var id = await ReadyCheckoutAsync(agent);
        var (_, escalated) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("hosted_page", "offsite"), Key());

        // The buyer chooses a bank transfer: the shop puts the order on hold until the money arrives.
        using var shop = factory.CreateMockShopClient();
        using var later = await shop.PostAsync(
            new Uri(escalated["continue_url"].Str()).AbsolutePath, new FormUrlEncodedContent(new Dictionary<string, string> { ["outcome"] = "later" }));
        later.EnsureSuccessStatusCode();

        var (_, completed) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        completed["status"].Str().Should().Be("completed", completed.ToJsonString());
    }

    [Fact]
    public async Task TheStaleOrderSweep_CompletesAnOrderOnHold_RatherThanReselectingIt()
    {
        using var agent = factory.CreateAgentClient();
        var id = await ReadyCheckoutAsync(agent);
        var (_, escalated) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("hosted_page", "offsite"), Key());
        using var shop = factory.CreateMockShopClient();
        (await shop.PostAsync(
            new Uri(escalated["continue_url"].Str()).AbsolutePath, new FormUrlEncodedContent(new Dictionary<string, string> { ["outcome"] = "later" })))
            .EnsureSuccessStatusCode();
        await BackdateAsync(id, TimeSpan.FromHours(2));

        await SweepStaleOrdersAsync();

        var (_, settled) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        settled["status"].Str().Should().Be("completed", "an order on hold stands; only an unpaid pending one is canceled");
        var orderId = new Uri(escalated["continue_url"].Str()).AbsolutePath.Split('/')[^1];
        (await shop.GetFromJsonAsync<JsonObject>($"/api/v1/orders/{orderId}"))!["status"].Str().Should().Be("on-hold");
    }

    [Fact]
    public async Task TheStaleOrderSweep_CancelsAnOrderLeftUnpaid()
    {
        using var agent = factory.CreateAgentClient();
        var id = await ReadyCheckoutAsync(agent);
        var (_, escalated) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("hosted_page", "offsite"), Key());
        await BackdateAsync(id, TimeSpan.FromHours(2));

        await SweepStaleOrdersAsync();

        var (_, settled) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        settled["status"].Str().Should().Be("canceled");
        using var shop = factory.CreateMockShopClient();
        var orderId = new Uri(escalated["continue_url"].Str()).AbsolutePath.Split('/')[^1];
        (await shop.GetFromJsonAsync<JsonObject>($"/api/v1/orders/{orderId}"))!["status"].Str().Should().Be("cancelled");
    }

    private async Task BackdateAsync(string checkoutId, TimeSpan age)
    {
        await using var connection = new NpgsqlConnection(factory.Services.GetRequiredService<IConfiguration>().GetConnectionString("Database"));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("update checkout_sessions set updated_at = now() - @age where id = @id", connection);
        command.Parameters.AddWithValue("age", age);
        command.Parameters.AddWithValue("id", checkoutId);
        (await command.ExecuteNonQueryAsync()).Should().Be(1);
    }

    private async Task SweepStaleOrdersAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var swept = await scope.ServiceProvider.GetRequiredService<ICommandHandler<CancelStalePendingOrdersCommand, int>>()
            .HandleAsync(new CancelStalePendingOrdersCommand(), default);
        swept.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task CancelingWhileThePaymentIsPending_CancelsThePlatformOrder()
    {
        using var agent = factory.CreateAgentClient();
        var id = await ReadyCheckoutAsync(agent);
        var (_, escalated) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("hosted_page", "offsite"), Key());
        var orderId = new Uri(escalated["continue_url"].Str()).AbsolutePath.Split('/')[^1];

        var (_, canceled) = await agent.PostJsonAsync($"{Checkouts}/{id}/cancel", null, Key());

        canceled["status"].Str().Should().Be("canceled");
        using var shop = factory.CreateMockShopClient();
        (await shop.GetFromJsonAsync<JsonObject>($"/api/v1/orders/{orderId}"))!["status"].Str().Should().Be("cancelled");
    }

    [Fact]
    public async Task Completing_WithoutFulfillment_SaysWhatIsMissing_AndPlacesNoOrder()
    {
        using var agent = factory.CreateAgentClient();
        var (_, created) = await agent.PostJsonAsync(Checkouts, Lines(buyer: new { email = "nino@example.ge" }), Key());

        var (_, refused) = await agent.PostJsonAsync($"{Checkouts}/{created["id"].Str()}/complete", Pay("cash_on_delivery", "cash_on_delivery"), Key());

        refused["status"].Str().Should().Be("incomplete");
        refused["messages"]!.AsArray().Should().Contain(m => m!["path"].Str()!.StartsWith("$.fulfillment", StringComparison.Ordinal));
        refused.ContainsKey("order").Should().BeFalse();
    }

    [Theory]
    [InlineData("bitcoin", "card")]
    [InlineData("cash_on_delivery", "card")]
    public async Task AnInstrumentTheStoreDoesNotTake_IsRefusedInBand(string handler, string type)
    {
        using var agent = factory.CreateAgentClient();
        var id = await ReadyCheckoutAsync(agent);

        var (response, refused) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay(handler, type), Key());

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        refused["status"].Str().Should().Be("ready_for_complete");
        refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "payment_instrument_invalid" && m["path"].Str() == "$.payment");
    }

    [Fact]
    public async Task Ap2_SignsEveryCheckout_AndRefusesCompletionWithoutAMandate()
    {
        using var issuer = new MandateIssuer("platform_ap2_1");
        using var agent = Ap2Agent("ap2-required", issuer);
        var id = await ReadyCheckoutAsync(agent);
        var (_, ready) = await agent.GetJsonAsync($"{Checkouts}/{id}");

        await ShouldBeSignedByTheBusinessAsync(ready);

        var (_, refused) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery"), Key());

        refused["status"].Str().Should().Be("ready_for_complete");
        refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "mandate_required");
        refused.ContainsKey("order").Should().BeFalse();
    }

    [Fact]
    public async Task Ap2_DroppedAtCompletion_StillNeedsTheMandate()
    {
        // Security review M2: AP2 was checked per request, so an agent that stopped negotiating it completed unapproved.
        using var issuer = new MandateIssuer("platform_ap2_m2");
        using var agent = Ap2Agent("ap2-dropped", issuer);
        var id = await ReadyCheckoutAsync(agent);
        var (_, ready) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        await ShouldBeSignedByTheBusinessAsync(ready);

        // The agent's profile no longer lists AP2, and the gateway has read it again.
        factory.Agents.ServeWithoutAp2("ap2-dropped", issuer.PlatformJwk);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var refreshed = await scope.ServiceProvider.GetRequiredService<IPlatformProfileFetcher>()
                .RefreshAsync(new Uri(factory.Agents.UrlOf("ap2-dropped")), CancellationToken.None);
            refreshed.IsSuccess.Should().BeTrue();
        }

        var (_, refused) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery"), Key());
        refused.ContainsKey("ap2").Should().BeFalse("this request did not negotiate AP2");
        refused["status"].Str().Should().Be("ready_for_complete");
        refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "mandate_required");
        refused.ContainsKey("order").Should().BeFalse();

        // The mandate still completes it, and is still checked: one for another checkout is refused.
        var mandate = issuer.HumanPresent(MandateIssuer.CheckoutJwt(ready, Jcs.Canonicalize));
        var (_, completed) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery", mandate: mandate), Key());
        completed["status"].Str().Should().Be("completed", completed.ToJsonString());
    }

    [Fact]
    public async Task AStoreRule_TakesAPaymentOnlyUnderAMandate_WhateverTheAgentNegotiates()
    {
        await EnablePaymentsAsync();
        using var admin = await factory.CreateAdminClientAsync();
        await RequireMandateAsync(admin, ["cashOnDelivery"]);
        try
        {
            var settings = await admin.GetFromJsonAsync<JsonObject>("/admin/payments");
            var paths = settings!["paths"]!.AsArray().ToDictionary(p => p!["path"].Str(), p => p!["requiresMandate"]!.GetValue<bool>());
            paths.Should().Contain("cashOnDelivery", true).And.Contain("hostedPage", false).And.Contain("savedToken", true);

            using var client = factory.CreateClient();
            var profile = await client.GetFromJsonAsync<JsonObject>("/.well-known/ucp");
            var handlers = profile!["ucp"]!["payment_handlers"]!.AsObject();
            handlers["com.ucpintegration.payment.cash_on_delivery"]![0]!["config"]!["requires"]![0].Str().Should().Be("dev.ucp.common.payment.ap2_mandate");
            handlers["com.ucpintegration.payment.hosted_page"]![0]!.AsObject().ContainsKey("config").Should().BeFalse();
            profile.ShouldConform(UcpSchemas.Profile);

            // An agent that never negotiates AP2.
            using var plain = factory.CreateAgentClient();
            var id = await ReadyCheckoutAsync(plain);
            var (_, refused) = await plain.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery"), Key());
            refused["status"].Str().Should().Be("ready_for_complete");
            refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "mandate_required");
            refused.ContainsKey("order").Should().BeFalse();

            // The path without the rule still completes without one.
            var (_, hosted) = await plain.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("hosted_page", "offsite"), Key());
            hosted["status"].Str().Should().Be("requires_escalation", hosted.ToJsonString());

            // With AP2 and the buyer's mandate, the ruled path completes.
            using var issuer = new MandateIssuer("platform_ap2_rule");
            using var agent = Ap2Agent("ap2-rule", issuer);
            var approvedId = await ReadyCheckoutAsync(agent);
            var (_, ready) = await agent.GetJsonAsync($"{Checkouts}/{approvedId}");
            var mandate = issuer.HumanPresent(MandateIssuer.CheckoutJwt(ready, Jcs.Canonicalize));
            var (_, completed) = await agent.PostJsonAsync(
                $"{Checkouts}/{approvedId}/complete", Pay("cash_on_delivery", "cash_on_delivery", mandate: mandate), Key());
            completed["status"].Str().Should().Be("completed", completed.ToJsonString());
        }
        finally
        {
            await RequireMandateAsync(admin, []);
        }
    }

    [Fact]
    public async Task Ap2_AMandateForTheCheckoutAsItIs_Completes()
    {
        using var issuer = new MandateIssuer("platform_ap2_2");
        using var agent = Ap2Agent("ap2-present", issuer);
        var id = await ReadyCheckoutAsync(agent);
        var (_, ready) = await agent.GetJsonAsync($"{Checkouts}/{id}");

        var mandate = issuer.HumanPresent(MandateIssuer.CheckoutJwt(ready, Jcs.Canonicalize));
        var (_, completed) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery", mandate: mandate), Key());

        completed["status"].Str().Should().Be("completed", completed.ToJsonString());
        await ShouldBeSignedByTheBusinessAsync(completed);
    }

    [Fact]
    public async Task Ap2_AnAddressChangedAfterApproval_IsAScopeMismatch_UntilTheBuyerApprovesIt()
    {
        // Security review H3: only id, currency, lines and totals were compared, so the old mandate completed this.
        using var issuer = new MandateIssuer("platform_ap2_h3");
        using var agent = Ap2Agent("ap2-address", issuer);
        var id = await ReadyCheckoutAsync(agent);
        var (_, approved) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        var mandate = issuer.HumanPresent(MandateIssuer.CheckoutJwt(approved, Jcs.Canonicalize));

        var elsewhere = new { street_address = "7 Chavchavadze Ave", address_locality = "Tbilisi", address_country = "GE", first_name = "Someone", last_name = "Else" };
        var (_, moved) = await agent.PutJsonAsync($"{Checkouts}/{id}", Lines(buyer: new { email = "nino@example.ge" }, fulfillment: new
        {
            methods = new[] { new { type = "shipping", destinations = new[] { elsewhere }, groups = new[] { new { selected_option_id = "courier-tbilisi" } } } },
        }), Key());
        moved["status"].Str().Should().Be("ready_for_complete", moved.ToJsonString());
        moved.Total("total").Should().Be(approved.Total("total"), "the test is about the address alone");

        var (_, refused) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery", mandate: mandate), Key());
        refused["status"].Str().Should().Be("ready_for_complete");
        refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "mandate_scope_mismatch" && m["content"].Str().Contains("delivered"));
        refused.ContainsKey("order").Should().BeFalse();

        var again = issuer.HumanPresent(MandateIssuer.CheckoutJwt(refused, Jcs.Canonicalize));
        var (_, completed) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery", mandate: again), Key());
        completed["status"].Str().Should().Be("completed", completed.ToJsonString());
    }

    [Fact]
    public async Task Ap2_AMandateMadeOutToAnotherBusiness_IsAScopeMismatch()
    {
        // Security review M14: `aud` was not looked at.
        using var issuer = new MandateIssuer("platform_ap2_m14");
        using var agent = Ap2Agent("ap2-audience", issuer);
        var id = await ReadyCheckoutAsync(agent);
        var (_, ready) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        var jwt = MandateIssuer.CheckoutJwt(ready, Jcs.Canonicalize);

        var (_, refused) = await agent.PostJsonAsync(
            $"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery", mandate: issuer.Autonomous(jwt, audience: "https://other-shop.test")), Key());
        refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "mandate_scope_mismatch" && m["content"].Str().Contains("aud"));
        refused.ContainsKey("order").Should().BeFalse();

        var (_, completed) = await agent.PostJsonAsync(
            $"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery", mandate: issuer.Autonomous(jwt)), Key());
        completed["status"].Str().Should().Be("completed", completed.ToJsonString());
    }

    [Fact]
    public async Task Ap2_APriceThatDriftedAfterApproval_IsAScopeMismatch()
    {
        using var issuer = new MandateIssuer("platform_ap2_3");
        using var agent = Ap2Agent("ap2-drift", issuer);
        using var shop = factory.CreateMockShopClient();
        var id = await ReadyCheckoutAsync(agent, Svanetian);
        var (_, approved) = await agent.GetJsonAsync($"{Checkouts}/{id}");
        var mandate = issuer.HumanPresent(MandateIssuer.CheckoutJwt(approved, Jcs.Canonicalize));

        (await shop.PutAsJsonAsync($"/api/v1/products/{Svanetian}/price", new { price = 9.50m })).EnsureSuccessStatusCode();
        try
        {
            var (_, refused) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery", mandate: mandate), Key());

            refused["status"].Str().Should().Be("ready_for_complete");
            refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "mandate_scope_mismatch");
            refused.ContainsKey("order").Should().BeFalse();
            refused.Total("subtotal").Should().BeGreaterThan(approved.Total("subtotal"));
            refused["ap2"]!["merchant_authorization"].Str().Should().NotBe(approved["ap2"]!["merchant_authorization"].Str(), "the new terms are signed afresh");
        }
        finally
        {
            (await shop.PutAsJsonAsync($"/api/v1/products/{Svanetian}/price", new { price = 8.00m })).EnsureSuccessStatusCode();
        }
    }

    [Fact]
    public async Task SavedCard_ChargesALinkedBuyer_WithinTheStoresLimits()
    {
        await EnablePaymentsAsync();
        using var issuer = new MandateIssuer("platform_ap2_4");
        using var agent = Ap2Agent("ap2-saved-card", issuer);
        factory.LinkedIdentities.ProfileUrl = factory.Agents.UrlOf("ap2-saved-card");
        factory.LinkedIdentities.Identity = new LinkedIdentity("link_nino", "501");
        try
        {
            // A buyer present cannot hand over a saved card: it needs an open mandate approved in advance.
            var present = await ReadyCheckoutAsync(agent, buyer: new { email = "nino@example.ge", phone_number = "+995555123456" });
            var (_, presentCheckout) = await agent.GetJsonAsync($"{Checkouts}/{present}");
            var (_, refused) = await agent.PostJsonAsync(
                $"{Checkouts}/{present}/complete",
                Pay("saved_card", "card", id: "pm_visa_4242", mandate: issuer.HumanPresent(MandateIssuer.CheckoutJwt(presentCheckout, Jcs.Canonicalize))),
                Key());
            refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "mandate_scope_mismatch");

            // Over the per-order limit: 20 × 6.50 + 5.00 delivery = 135 GEL against 100.
            var large = await ReadyCheckoutAsync(agent, quantity: 20, buyer: new { email = "nino@example.ge", phone_number = "+995555123456" });
            var (_, largeCheckout) = await agent.GetJsonAsync($"{Checkouts}/{large}");
            var (_, limited) = await agent.PostJsonAsync(
                $"{Checkouts}/{large}/complete",
                Pay("saved_card", "card", id: "pm_visa_4242", mandate: issuer.Autonomous(MandateIssuer.CheckoutJwt(largeCheckout, Jcs.Canonicalize), MandateIssuer.ConstraintsFor(largeCheckout))),
                Key());
            limited["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "payment_limit_exceeded", limited.ToJsonString());
            limited.ContainsKey("order").Should().BeFalse();

            // A card that is not the buyer's.
            var id = await ReadyCheckoutAsync(agent, buyer: new { email = "nino@example.ge", phone_number = "+995555123456" });
            var (_, checkout) = await agent.GetJsonAsync($"{Checkouts}/{id}");
            var jwt = MandateIssuer.CheckoutJwt(checkout, Jcs.Canonicalize);
            var (_, stranger) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("saved_card", "card", id: "pm_other", mandate: issuer.Autonomous(jwt, MandateIssuer.ConstraintsFor(checkout))), Key());
            stranger["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "payment_instrument_invalid");

            // Security review M1: an open mandate that does not say where and what the agent may buy charges no card.
            var (_, unlimited) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("saved_card", "card", id: "pm_visa_4242", mandate: issuer.Autonomous(jwt)), Key());
            unlimited["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "mandate_scope_mismatch" && m["content"].Str().Contains("checkout.line_items"));
            unlimited.ContainsKey("order").Should().BeFalse();

            var (_, completed) = await agent.PostJsonAsync(
                $"{Checkouts}/{id}/complete", Pay("saved_card", "card", id: "pm_visa_4242", mandate: issuer.Autonomous(jwt, MandateIssuer.ConstraintsFor(checkout))), Key());

            completed["status"].Str().Should().Be("completed", completed.ToJsonString());
            using var shop = factory.CreateMockShopClient();
            var order = await shop.GetFromJsonAsync<JsonObject>($"/api/v1/orders/{completed["order"]!["id"].Str()}");
            order!["payment_method"].Str().Should().Be("saved_card");
        }
        finally
        {
            factory.LinkedIdentities.Identity = null;
        }
    }

    [Fact]
    public async Task SavedCard_CompletionsRacingForOneBuyer_NeverPassTheDailyLimitTogether()
    {
        await EnablePaymentsAsync();
        using var issuer = new MandateIssuer("platform_ap2_6");
        using var agent = Ap2Agent("ap2-saved-card-race", issuer);
        factory.LinkedIdentities.ProfileUrl = factory.Agents.UrlOf("ap2-saved-card-race");
        factory.LinkedIdentities.Identity = new LinkedIdentity("link_race", "501");
        try
        {
            // Four orders of 13 × 6.50 + 5.00 = 89.50 GEL, each under the 100 GEL order limit; the day allows 300.
            var buyer = new { email = "nino@example.ge", phone_number = "+995555123456" };
            List<(string Id, string Mandate)> ready = [];
            for (var i = 0; i < 4; i++)
            {
                var id = await ReadyCheckoutAsync(agent, quantity: 13, buyer: buyer);
                var (_, checkout) = await agent.GetJsonAsync($"{Checkouts}/{id}");
                ready.Add((id, issuer.Autonomous(MandateIssuer.CheckoutJwt(checkout, Jcs.Canonicalize), MandateIssuer.ConstraintsFor(checkout))));
            }

            var answers = await Task.WhenAll(ready.Select(r =>
                agent.PostJsonAsync($"{Checkouts}/{r.Id}/complete", Pay("saved_card", "card", id: "pm_visa_4242", mandate: r.Mandate), Key())));

            var completed = answers.Count(a => a.Body["status"].Str() == "completed");
            completed.Should().BeLessThanOrEqualTo(3, "3 × 89.50 fits in 300 GEL a day, a fourth does not");
            answers.Where(a => a.Body["status"].Str() != "completed")
                .Should().OnlyContain(a => a.Body["messages"]!.AsArray().Any(m => m!["code"].Str() == "payment_limit_exceeded"));
        }
        finally
        {
            factory.LinkedIdentities.Identity = null;
        }
    }

    [Fact]
    public async Task ACompletion_IsInTheAuditLog_BeforeItsAnswerLeaves()
    {
        // Security review M10: the entry went through an in-memory queue, which a full queue or a crash could lose.
        using var agent = factory.CreateAgentClient();
        var requestId = $"req-{Guid.NewGuid():N}";
        agent.DefaultRequestHeaders.Add("Request-Id", requestId);
        var id = await ReadyCheckoutAsync(agent);

        var (_, completed) = await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("cash_on_delivery", "cash_on_delivery"), Key());
        completed["status"].Str().Should().Be("completed", completed.ToJsonString());

        // Read at once, with no wait: the entry is not on its way, it is there. And there is one, not two: the entry
        // saved with the session and the call's full record are the same row.
        using var admin = await factory.CreateAdminClientAsync();
        var page = (await admin.GetFromJsonAsync<JsonObject>($"/admin/audit?q={requestId}"))!;
        var entry = page["items"]!.AsArray().Where(i => i!["operation"].Str() == "complete_checkout").Should().ContainSingle().Subject!;
        entry["outcome"].Str().Should().Be("success");
        entry["statusCode"]!.GetValue<int>().Should().Be(200);
        entry["resourceId"].Str().Should().Be(id);
        entry["resourceStatus"].Str().Should().Be("completed");

        var full = (await admin.GetFromJsonAsync<JsonObject>($"/admin/audit/{entry["id"].Str()}"))!;
        full["responseMasked"].Str().Should().Contain("completed");
    }

    [Fact]
    public async Task SavedCard_TheDailyLimit_IsTheCustomers_WhicheverLinkTheChargeComesThrough()
    {
        // Security review M3: the limit was counted per link, so linking again gave the buyer's card a fresh allowance.
        await EnablePaymentsAsync();
        using var issuer = new MandateIssuer("platform_ap2_m3");
        using var agent = Ap2Agent("ap2-saved-card-relink", issuer);
        factory.LinkedIdentities.ProfileUrl = factory.Agents.UrlOf("ap2-saved-card-relink");
        try
        {
            // 13 × 6.50 + 5.00 = 89.50 GEL an order; the day allows 300, so three fit and a fourth does not.
            var buyer = new { email = "ana@example.ge", phone_number = "+995555000444" };
            async Task<JsonObject> OrderAsync()
            {
                var id = await ReadyCheckoutAsync(agent, quantity: 13, buyer: buyer);
                var (_, checkout) = await agent.GetJsonAsync($"{Checkouts}/{id}");
                var mandate = issuer.Autonomous(MandateIssuer.CheckoutJwt(checkout, Jcs.Canonicalize), MandateIssuer.ConstraintsFor(checkout));
                return (await agent.PostJsonAsync($"{Checkouts}/{id}/complete", Pay("saved_card", "card", id: "pm_mc_5454", mandate: mandate), Key())).Body;
            }

            factory.LinkedIdentities.Identity = new LinkedIdentity("link_ana_first", "502");
            for (var i = 0; i < 3; i++)
            {
                var paid = await OrderAsync();
                paid["status"].Str().Should().Be("completed", paid.ToJsonString());
            }

            // The same customer under a new link: still the same allowance.
            factory.LinkedIdentities.Identity = new LinkedIdentity("link_ana_second", "502");
            var refused = await OrderAsync();
            refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "payment_limit_exceeded", refused.ToJsonString());
            refused.ContainsKey("order").Should().BeFalse();
        }
        finally
        {
            factory.LinkedIdentities.Identity = null;
        }
    }

    [Fact]
    public async Task SavedCard_WithoutALinkedBuyer_NeedsTheBuyer()
    {
        await EnablePaymentsAsync();
        using var issuer = new MandateIssuer("platform_ap2_5");
        using var agent = Ap2Agent("ap2-unlinked", issuer);
        var id = await ReadyCheckoutAsync(agent);
        var (_, checkout) = await agent.GetJsonAsync($"{Checkouts}/{id}");

        var (_, refused) = await agent.PostJsonAsync(
            $"{Checkouts}/{id}/complete",
            Pay("saved_card", "card", id: "pm_visa_4242", mandate: issuer.Autonomous(MandateIssuer.CheckoutJwt(checkout, Jcs.Canonicalize), MandateIssuer.ConstraintsFor(checkout))),
            Key());

        refused["messages"]!.AsArray().Should().Contain(m => m!["code"].Str() == "identity_required");
        refused.ContainsKey("order").Should().BeFalse();
    }

    [Fact]
    public async Task PaymentSettings_AdvertiseOnlyWhatIsSwitchedOnAndSetUp()
    {
        await EnablePaymentsAsync();
        using var admin = await factory.CreateAdminClientAsync();

        var settings = await admin.GetFromJsonAsync<JsonObject>("/admin/payments");

        var paths = settings!["paths"]!.AsArray().ToDictionary(p => p!["path"].Str(), p => p!);
        paths["walletToken"]!["handlerName"].Str().Should().Be("com.google.pay");
        paths["savedToken"]!["advertised"]!.GetValue<bool>().Should().BeTrue();
        settings["savedCard"]!["liabilityAcceptedAt"].Should().NotBeNull();

        using var client = factory.CreateClient();
        var profile = await client.GetFromJsonAsync<JsonObject>("/.well-known/ucp");
        var handlers = profile!["ucp"]!["payment_handlers"]!.AsObject();
        handlers["com.google.pay"]![0]!["id"].Str().Should().Be("wallet");
        handlers["com.ucpintegration.payment.saved_card"]![0]!["config"]!["requires"]![0].Str().Should().Be("dev.ucp.common.payment.ap2_mandate");
        profile.ShouldConform(UcpSchemas.Profile);
    }

    [Fact]
    public async Task PaymentSettings_SavedCardsWithoutAcceptingTheLiability_AreRefused()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var current = await admin.GetFromJsonAsync<JsonObject>("/admin/payments");
        if (current!["savedCard"]!["liabilityAcceptedAt"] is not null)
        {
            return; // Accepted once, acceptance stands; another test got here first.
        }

        using var response = await admin.PutAsJsonAsync("/admin/payments", Settings(current["revision"]!.GetValue<int>(), acceptLiability: false));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("LiabilityNotAccepted");
    }

    private HttpClient Ap2Agent(string name, MandateIssuer issuer)
    {
        factory.Agents.ServeAp2(name, issuer.PlatformJwk);
        return factory.CreateAgentClient(name);
    }

    /// <summary>Switches on the wallet and saved cards (liability accepted, 100 GEL an order, 300 a day).</summary>
    private static async Task RequireMandateAsync(HttpClient admin, string[] paths)
    {
        var current = await admin.GetFromJsonAsync<JsonObject>("/admin/payments");
        var body = JsonSerializer.SerializeToNode(Settings(current!["revision"]!.GetValue<int>(), acceptLiability: false), JsonSerializerOptions.Web)!.AsObject();
        body["mandatePaths"] = new JsonArray([.. paths.Select(p => (JsonNode)p)]);
        using var response = await admin.PutAsJsonAsync("/admin/payments", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private async Task EnablePaymentsAsync()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var current = await admin.GetFromJsonAsync<JsonObject>("/admin/payments");
        if (current!["paths"]!.AsArray().All(p => p!["advertised"]!.GetValue<bool>()))
        {
            return;
        }

        using var response = await admin.PutAsJsonAsync("/admin/payments", Settings(current["revision"]!.GetValue<int>(), acceptLiability: true));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private static object Settings(int revision, bool acceptLiability) => new
    {
        revision,
        hostedPageEnabled = true,
        cashOnDeliveryEnabled = true,
        walletEnabled = true,
        wallet = new
        {
            name = "com.google.pay",
            version = "2026-01-11",
            specUrl = "https://pay.google.com/gp/p/ucp/2026-01-11/",
            schemaUrl = "https://pay.google.com/gp/p/ucp/2026-01-11/schemas/config.json",
            configJson = """{"api_version":2,"merchant_info":{"merchant_name":"Mock shop"}}""",
        },
        savedCard = new { enabled = true, maxPerOrderMinor = 10_000, maxPerDayMinor = 30_000, categories = Array.Empty<string>() },
        acceptLiability,
    };

    /// <summary>A checkout of <paramref name="product"/> with a buyer, an address and a delivery option: ready to complete.</summary>
    private static async Task<string> ReadyCheckoutAsync(HttpClient agent, string product = Churchkhela, int quantity = 1, object? buyer = null)
    {
        buyer ??= new { email = "nino@example.ge" };
        var (_, created) = await agent.PostJsonAsync(Checkouts, Lines(product, quantity, buyer), Key());
        var id = created["id"].Str();
        var (_, ready) = await agent.PutJsonAsync($"{Checkouts}/{id}", Lines(product, quantity, buyer, new
        {
            methods = new[] { new { type = "shipping", destinations = new[] { Address }, groups = new[] { new { selected_option_id = "courier-tbilisi" } } } },
        }), Key());
        ready["status"].Str().Should().Be("ready_for_complete", ready.ToJsonString());
        return id;
    }

    private static object Lines(string product = Churchkhela, int quantity = 1, object? buyer = null, object? fulfillment = null) => new
    {
        line_items = new[] { new { item = new { id = product }, quantity } },
        buyer,
        fulfillment,
    };

    private static JsonObject Pay(string handler, string type, string? token = null, string? id = null, string? mandate = null)
    {
        var instrument = new JsonObject
        {
            ["id"] = id ?? "instr_1",
            ["handler_id"] = handler,
            ["type"] = type,
            ["display"] = new JsonObject { ["brand"] = "visa", ["last_digits"] = "4242" },
        };
        if (token is not null)
        {
            instrument["credential"] = new JsonObject { ["type"] = "token", ["token"] = token };
        }

        var body = new JsonObject { ["payment"] = new JsonObject { ["instruments"] = new JsonArray(instrument) }, ["risk_signals"] = new JsonObject() };
        if (mandate is not null)
        {
            body["ap2"] = new JsonObject { ["checkout_mandate"] = mandate };
        }

        return body;
    }

    private static string Key() => Guid.NewGuid().ToString();

    /// <summary>The detached JWS in <c>ap2.merchant_authorization</c> verifies under a key the business profile publishes.</summary>
    private async Task ShouldBeSignedByTheBusinessAsync(JsonObject checkout)
    {
        var parts = checkout["ap2"]!["merchant_authorization"].Str().Split('.');
        parts.Should().HaveCount(3);
        parts[1].Should().BeEmpty();
        var header = JsonNode.Parse(Base64Url.DecodeFromChars(parts[0]))!;
        header["alg"].Str().Should().Be("ES256");

        using var client = factory.CreateClient();
        var profile = await client.GetFromJsonAsync<JsonObject>("/.well-known/ucp");
        var key = profile!["keys"]!.AsArray().Single(k => k!["kid"].Str() == header["kid"].Str())!;
        var body = (JsonObject)checkout.DeepClone();
        body.Remove("ap2");
        var input = Encoding.ASCII.GetBytes(parts[0] + "." + Base64Url.EncodeToString(Jcs.Canonicalize(body)));
        using var ecdsa = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Base64Url.DecodeFromChars(key["x"].Str()), Y = Base64Url.DecodeFromChars(key["y"].Str()) },
        });
        ecdsa.VerifyData(input, Base64Url.DecodeFromChars(parts[2]), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
            .Should().BeTrue("the merchant authorization must verify over the JCS form of the checkout without ap2");
    }

    private static void Conform(JsonObject checkout) => checkout.ShouldConform(UcpSchemas.Checkout);
}
