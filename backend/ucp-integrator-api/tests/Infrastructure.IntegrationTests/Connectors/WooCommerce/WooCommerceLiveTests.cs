using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Testing;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.WooCommerce;

/// <summary>
/// The bundled WooCommerce template against a real shop: WordPress, WooCommerce and the companion plugin, as
/// backend/ucp-integrator-woocommerce-plugin/dev starts them. Run with <c>UCP_WOO_URL=http://localhost:8095</c>;
/// add <c>UCP_WOO_RECORD=1</c> to refresh the replay fixture (Fixtures/woocommerce-exchanges.json).
/// </summary>
[Trait("Category", "WooCommerceLive")]
public sealed class WooCommerceLiveTests : IDisposable
{
    private const string SecretRef = "woocommerce-connector-secret";

    private readonly ExchangeRecorder _recorder = new();
    private readonly EngineHost _engine;
    private readonly ConnectorDefinition _definition;

    public WooCommerceLiveTests()
    {
        var url = Environment.GetEnvironmentVariable(LiveWooCommerceFactAttribute.UrlVariable) ?? "http://localhost:8095";
        _engine = new EngineHost(
            wooCommerceBaseUrl: url,
            configure: services => services.AddHttpClient(ConnectorHttp.ClientName).AddHttpMessageHandler(() => _recorder));
        _engine.Vault.Set(SecretRef, LiveWooCommerceFactAttribute.Secret);
        _definition = _engine.Get<IConnectorTemplates>().Find("woocommerce")!.Definition with
        {
            PaymentPaths = [PaymentPath.HostedPage, PaymentPath.WalletToken, PaymentPath.CashOnDelivery, PaymentPath.SavedToken],
        };
    }

    public void Dispose() => _engine.Dispose();

    [LiveWooCommerceFact]
    public async Task FullTestRun_PassesEveryOperation()
    {
        var runner = new TestRunner(_engine.Get<IOperationExecutor>(), _engine.Get<ISampleInputRenderer>());

        var results = await runner.RunAsync(_definition, OperationCatalog.All.Select(o => o.Key), new Dictionary<string, JsonNode>(), CancellationToken.None);

        results.Where(r => !r.Passed)
            .Select(r => $"{r.OperationKey}: {r.Failure} | sent {r.Exchange?.Request.Body} | got {r.Exchange?.Response?.Body}")
            .Should().BeEmpty();
        _recorder.Exchanges.Should().HaveCount(results.Count, "every operation makes exactly one call");
        if (Environment.GetEnvironmentVariable("UCP_WOO_RECORD") == "1")
        {
            Record(results);
        }
    }

    [LiveWooCommerceFact]
    public async Task SetLines_MoreThanInStock_IsOutOfStock()
    {
        var cart = await CreateCartAsync();
        var product = await FirstSimpleProductAsync();

        var execution = await ExecuteAsync(OperationKeys.CartSetLines, new JsonObject
        {
            ["cartRef"] = cart,
            ["lines"] = new JsonArray(new JsonObject { ["productId"] = product, ["quantity"] = 100_000 }),
        });

        execution.Failure!.Code.Should().Be("outOfStock");
    }

    [LiveWooCommerceFact]
    public async Task ApplyDiscountCodes_UnknownCode_IsDiscountInvalid()
    {
        var cart = await CartWithOneLineAsync();

        var execution = await ExecuteAsync(OperationKeys.CartApplyDiscountCodes, new JsonObject
        {
            ["cartRef"] = cart,
            ["codes"] = new JsonArray("NO-SUCH-CODE"),
        });

        execution.Failure!.Code.Should().Be("discountInvalid");
    }

    [LiveWooCommerceFact]
    public async Task ApplyDiscountCodes_ReportsTheCodeAsTheAgentSpelledIt()
    {
        var cart = await CartWithOneLineAsync();

        var applied = await ExecuteAsync(OperationKeys.CartApplyDiscountCodes, new JsonObject
        {
            ["cartRef"] = cart,
            ["codes"] = new JsonArray("Welcome10"),
        });
        var read = await ExecuteAsync(OperationKeys.CartGet, new JsonObject { ["cartRef"] = cart });

        applied.Output!["discounts"]![0]!["code"]!.GetValue<string>().Should().Be("Welcome10", "WooCommerce stores welcome10");
        read.Output!["discounts"]![0]!["code"]!.GetValue<string>().Should().Be("Welcome10");
    }

    [LiveWooCommerceFact]
    public async Task CartGet_ExpiredToken_IsNotFound_InsteadOfAnEmptyCart()
    {
        var execution = await ExecuteAsync(OperationKeys.CartGet, new JsonObject { ["cartRef"] = "eyJhbGciOiJIUzI1NiJ9.eyJ1c2VyX2lkIjoidF94In0.bm90LXZhbGlk" });

        execution.Failure!.Code.Should().Be("notFound");
    }

    [LiveWooCommerceFact]
    public async Task SetLines_ThenClear_LeavesAnEmptyCart()
    {
        var cart = await CartWithOneLineAsync();

        var execution = await ExecuteAsync(OperationKeys.CartSetLines, new JsonObject { ["cartRef"] = cart, ["lines"] = new JsonArray() });

        execution.Failure.Should().BeNull();
        execution.Output!["lines"]!.AsArray().Should().BeEmpty();
        execution.Output["ref"]!.GetValue<string>().Should().Be(cart);
    }

    [LiveWooCommerceFact]
    public async Task PlacePending_Twice_ReturnsTheSameOrder_AndCancelReleasesIt()
    {
        var cart = await CheckoutReadyCartAsync();

        var first = await ExecuteAsync(OperationKeys.OrderPlacePending, new JsonObject { ["cartRef"] = cart });
        var second = await ExecuteAsync(OperationKeys.OrderPlacePending, new JsonObject { ["cartRef"] = cart });
        var order = first.Output!["ref"]!.GetValue<string>();
        var cancelled = await ExecuteAsync(OperationKeys.OrderCancel, new JsonObject { ["orderRef"] = order });

        first.Output["status"]!.GetValue<string>().Should().Be("pending");
        second.Output!["ref"]!.GetValue<string>().Should().Be(order);
        cancelled.Output!["status"]!.GetValue<string>().Should().Be("cancelled");
    }

    [LiveWooCommerceFact]
    public async Task Pay_HostedPage_RedirectsToTheShopsPayForOrderPage()
    {
        var order = await PlacedOrderAsync();

        var paid = await ExecuteAsync(OperationKeys.PaymentPay, new JsonObject
        {
            ["orderRef"] = order,
            ["instrument"] = new JsonObject { ["type"] = "hostedPage" },
            ["returnUrl"] = "https://gateway.example/checkout/return/1",
        });

        paid.Output!["status"]!.GetValue<string>().Should().Be("redirect");
        paid.Output["redirectUrl"]!.GetValue<string>().Should().Contain("/order-pay/").And.Contain("pay_for_order=true");
    }

    [LiveWooCommerceFact]
    public async Task Pay_CashOnDelivery_IsDeferred_AndTheOrderIsProcessingUnpaid()
    {
        var order = await PlacedOrderAsync();

        var paid = await ExecuteAsync(OperationKeys.PaymentPay, new JsonObject
        {
            ["orderRef"] = order,
            ["instrument"] = new JsonObject { ["type"] = "cashOnDelivery" },
        });
        var read = await ExecuteAsync(OperationKeys.OrderGet, new JsonObject { ["orderRef"] = order });

        paid.Output!["status"]!.GetValue<string>().Should().Be("deferred");
        read.Output!["status"]!.GetValue<string>().Should().Be("processing");
    }

    [LiveWooCommerceFact]
    public async Task Pay_DeclinedWalletToken_IsFailed_WithTheGatewaysReason()
    {
        var order = await PlacedOrderAsync();

        var paid = await ExecuteAsync(OperationKeys.PaymentPay, new JsonObject
        {
            ["orderRef"] = order,
            ["instrument"] = new JsonObject { ["type"] = "walletToken", ["provider"] = "google_pay", ["token"] = "tok_0002" },
        });

        paid.Output!["status"]!.GetValue<string>().Should().Be("failed");
        paid.Output["failureReason"]!.GetValue<string>().Should().Contain("declined");
    }

    /// <summary>Inputs reach the engine as parsed JSON in the app; built nodes are re-parsed to match.</summary>
    private async Task<OperationExecution> ExecuteAsync(string operationKey, JsonObject input) =>
        await _engine.ExecuteAsync(_definition, operationKey, JsonNode.Parse(input.ToJsonString())!.AsObject());

    private async Task<string> CreateCartAsync() =>
        (await ExecuteAsync(OperationKeys.CartCreate, new JsonObject { ["currency"] = "GEL" })).Output!["ref"]!.GetValue<string>();

    private async Task<string> FirstSimpleProductAsync()
    {
        var page = await ExecuteAsync(OperationKeys.CatalogSearch, new JsonObject { ["query"] = "", ["pageSize"] = 20 });
        return page.Output!["items"]!.AsArray()
            .First(p => p!["available"]!.GetValue<bool>() && (p["variants"] is null || p["variants"]!.AsArray().Count == 0))!["id"]!.GetValue<string>();
    }

    private async Task<string> CartWithOneLineAsync()
    {
        var cart = await CreateCartAsync();
        var product = await FirstSimpleProductAsync();
        var set = await ExecuteAsync(OperationKeys.CartSetLines, new JsonObject
        {
            ["cartRef"] = cart,
            ["lines"] = new JsonArray(new JsonObject { ["productId"] = product, ["quantity"] = 1 }),
        });
        set.Failure.Should().BeNull();
        return cart;
    }

    private async Task<string> CheckoutReadyCartAsync()
    {
        var cart = await CartWithOneLineAsync();
        (await ExecuteAsync(OperationKeys.CartSetBuyer, new JsonObject
        {
            ["cartRef"] = cart,
            ["buyer"] = new JsonObject { ["fullName"] = "Nino Beridze", ["email"] = "nino@example.ge", ["phone"] = "+995555123456" },
        })).Failure.Should().BeNull();
        (await ExecuteAsync(OperationKeys.CartSetShippingAddress, new JsonObject
        {
            ["cartRef"] = cart,
            ["address"] = new JsonObject { ["fullName"] = "Nino Beridze", ["line1"] = "12 Rustaveli Ave", ["city"] = "Tbilisi", ["countryCode"] = "GE" },
        })).Failure.Should().BeNull();
        return cart;
    }

    private async Task<string> PlacedOrderAsync()
    {
        var placed = await ExecuteAsync(OperationKeys.OrderPlacePending, new JsonObject { ["cartRef"] = await CheckoutReadyCartAsync() });
        placed.Failure.Should().BeNull();
        return placed.Output!["ref"]!.GetValue<string>();
    }

    private void Record(IReadOnlyList<OperationTestResult> results, [CallerFilePath] string here = "")
    {
        var exchanges = new JsonArray();
        for (var i = 0; i < results.Count; i++)
        {
            var raw = _recorder.Exchanges[i];
            exchanges.Add(new JsonObject
            {
                ["operationKey"] = results[i].OperationKey,
                ["input"] = results[i].Input!.DeepClone(),
                ["request"] = new JsonObject
                {
                    ["method"] = raw["method"]!.DeepClone(),
                    ["path"] = raw["path"]!.DeepClone(),
                    ["query"] = raw["query"]!.DeepClone(),
                    ["body"] = raw["body"]?.DeepClone(),
                },
                ["response"] = new JsonObject
                {
                    ["status"] = raw["status"]!.DeepClone(),
                    ["headers"] = raw["headers"]!.DeepClone(),
                    ["body"] = raw["responseBody"]?.DeepClone(),
                },
                ["output"] = results[i].Output!.DeepClone(),
            });
        }

        var file = new JsonObject
        {
            ["recordedWith"] = "woocommerce template, full test run against backend/ucp-integrator-woocommerce-plugin/dev",
            ["siteUrl"] = LiveWooCommerceFactAttribute.Url,
            ["exchanges"] = exchanges,
        };
        var path = Path.Combine(Path.GetDirectoryName(here)!, "..", "Fixtures", "woocommerce-exchanges.json");
        File.WriteAllText(path, file.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
    }
}
