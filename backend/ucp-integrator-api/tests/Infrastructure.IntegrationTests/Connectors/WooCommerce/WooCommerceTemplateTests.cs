using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.Application.Connectors.Diagnostics;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.WooCommerce;

/// <summary>
/// The bundled WooCommerce template, replayed against exchanges recorded from a full test run against a real shop
/// (<see cref="WooCommerceLiveTests"/>): every operation must send the same request, signed as the companion plugin
/// expects, and map the shop's answer (including its Cart-Token and X-WP-TotalPages headers) to the same output.
/// </summary>
public sealed class WooCommerceTemplateTests : IDisposable
{
    private const string Secret = "replay-secret-0123456789abcdef0123456789";

    private static readonly Lazy<JsonArray> Recording = new(() => JsonNode.Parse(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Connectors", "Fixtures", "woocommerce-exchanges.json")))!["exchanges"]!.AsArray());

    private readonly WireMockServer _shop = WireMockServer.Start();
    private readonly EngineHost _engine;
    private readonly ConnectorDefinition _definition;

    public WooCommerceTemplateTests()
    {
        _engine = new EngineHost(wooCommerceBaseUrl: _shop.Url);
        _engine.Vault.Set("woocommerce-connector-secret", Secret);
        _definition = _engine.Get<IConnectorTemplates>().Find("woocommerce")!.Definition;
    }

    public static TheoryData<string> OperationKeys() => [.. Recording.Value.Select(e => (string)e!["operationKey"]!)];

    public void Dispose()
    {
        _engine.Dispose();
        _shop.Stop();
        _shop.Dispose();
    }

    [Fact]
    public void Template_HasNoProblems_AndPointsAtTheShopsRestRoot()
    {
        var diagnostics = new DefinitionDiagnostics(_engine.Get<IDefinitionSyntaxChecker>());

        diagnostics.Find(_definition).Should().BeEmpty();
        _definition.BaseUrl.Should().Be($"{_shop.Url}/wp-json");
    }

    [Fact]
    public void Template_MapsEveryOperation_ButOffersOnlyThePathsEveryShopHas()
    {
        var manifest = _definition.DeriveManifest();

        manifest.IsComplete.Should().BeTrue();
        _definition.Operations.Keys.Should().BeEquivalentTo(OperationCatalog.All.Select(o => o.Key));
        // Wallet tokens and saved cards depend on the shop's gateways: the operator turns them on (see the plugin's
        // /capabilities), never the template.
        _definition.PaymentPaths.Should().BeEquivalentTo([PaymentPath.HostedPage, PaymentPath.CashOnDelivery]);
    }

    [Fact]
    public void Recording_CoversEveryOperation() =>
        Recording.Value.Select(e => (string)e!["operationKey"]!).Should().BeEquivalentTo(OperationCatalog.All.Select(o => o.Key));

    [Theory]
    [MemberData(nameof(OperationKeys))]
    public async Task Operation_SendsTheRecordedRequestAndMapsTheRecordedResponse(string operationKey)
    {
        var recorded = Recording.Value.Single(e => (string)e!["operationKey"]! == operationKey)!;
        var sent = recorded["request"]!;
        var answer = recorded["response"]!;
        var request = Request.Create().WithPath((string)sent["path"]!).UsingMethod((string)sent["method"]!);
        var query = HttpUtility.ParseQueryString((string)sent["query"]!);
        foreach (var name in query.AllKeys)
        {
            request = request.WithParam(name!, query[name]!);
        }

        var response = Response.Create().WithStatusCode((int)answer["status"]!).WithBody(answer["body"]!.ToJsonString())
            .WithHeader("Content-Type", "application/json");
        foreach (var (name, value) in answer["headers"]!.AsObject())
        {
            response = response.WithHeader(name, (string)value!);
        }

        _shop.Given(request).RespondWith(response);

        var execution = await _engine.ExecuteAsync(_definition, operationKey, recorded["input"]!.DeepClone().AsObject());

        execution.Failure.Should().BeNull();
        JsonNode.DeepEquals(execution.Output, recorded["output"]).Should().BeTrue(
            "the output should match the recording, but was {0}", execution.Output?.ToJsonString());
        var message = _shop.LogEntries.Single().RequestMessage!;
        JsonNode.DeepEquals(string.IsNullOrEmpty(message.Body) ? null : JsonNode.Parse(message.Body), sent["body"]).Should().BeTrue(
            "the request body should match the recording, but was {0}", message.Body);
        CanonicalJson.Bind(execution.Output, OperationContracts.Get(operationKey).OutputType).IsSuccess.Should().BeTrue();
        SignatureOf(message).Should().Be(message.Headers!["X-UCP-Signature"].Single(), "the plugin verifies this signature");
    }

    /// <summary>The companion plugin's check: HMAC-SHA256 of "{timestamp}.{METHOD}.{path}.{query}.{body}".</summary>
    private static string SignatureOf(WireMock.IRequestMessage message)
    {
        var timestamp = message.Headers!["X-UCP-Timestamp"].Single();
        var query = message.RawQuery?.TrimStart('?') ?? string.Empty;
        var payload = $"{timestamp}.{message.Method}.{message.AbsolutePath}.{query}.{message.Body}";
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(payload)));
    }
}
