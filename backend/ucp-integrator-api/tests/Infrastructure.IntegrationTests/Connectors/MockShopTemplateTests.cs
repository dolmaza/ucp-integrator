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

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors;

/// <summary>
/// The bundled mock-shop template, replayed against exchanges recorded from a full test run against the real
/// mock shop: every operation must send the same request and map the shop's answer to the same canonical output.
/// </summary>
public sealed class MockShopTemplateTests : IDisposable
{
    private const string ApiKey = "mock-shop-dev-key";

    private readonly WireMockServer _shop = WireMockServer.Start();
    private readonly EngineHost _engine;
    private readonly ConnectorDefinition _definition;

    public MockShopTemplateTests()
    {
        _engine = new EngineHost(mockShopBaseUrl: _shop.Url);
        _engine.Vault.Set("mock-shop-api-key", ApiKey);
        _definition = _engine.Get<IConnectorTemplates>().Find("mock-shop")!.Definition;
    }

    public static TheoryData<string> OperationKeys() => [.. RecordedExchanges.All.Select(e => e.OperationKey)];

    public void Dispose()
    {
        _engine.Dispose();
        _shop.Stop();
        _shop.Dispose();
    }

    [Fact]
    public void Template_HasNoProblems()
    {
        var diagnostics = new DefinitionDiagnostics(_engine.Get<IDefinitionSyntaxChecker>());

        diagnostics.Find(_definition).Should().BeEmpty();
        _definition.BaseUrl.Should().Be($"{_shop.Url}/api/v1");
    }

    [Fact]
    public void Template_CoversEveryOperationAndPaymentPath()
    {
        var manifest = _definition.DeriveManifest();

        manifest.IsComplete.Should().BeTrue();
        manifest.UnsupportedPaymentPaths.Should().BeEmpty();
        _definition.Operations.Keys.Should().BeEquivalentTo(OperationCatalog.All.Select(o => o.Key));
    }

    [Fact]
    public void Recording_CoversEveryOperation() =>
        RecordedExchanges.All.Select(e => e.OperationKey).Should().BeEquivalentTo(OperationCatalog.All.Select(o => o.Key));

    [Theory]
    [MemberData(nameof(OperationKeys))]
    public async Task Operation_SendsTheRecordedRequestAndMapsTheRecordedResponse(string operationKey)
    {
        var recorded = RecordedExchanges.All.Single(e => e.OperationKey == operationKey);
        var request = Request.Create().WithPath(recorded.Path).UsingMethod(recorded.Method).WithHeader("X-Api-Key", ApiKey);
        var query = HttpUtility.ParseQueryString(recorded.Query);
        foreach (var name in query.AllKeys)
        {
            request = request.WithParam(name!, query[name]!);
        }

        _shop.Given(request).RespondWith(Response.Create().WithStatusCode(recorded.Status).WithBody(recorded.ResponseBody.ToJsonString())
            .WithHeader("Content-Type", "application/json"));

        var execution = await _engine.ExecuteAsync(_definition, operationKey, recorded.Input.DeepClone().AsObject());

        execution.Failure.Should().BeNull();
        JsonNode.DeepEquals(execution.Output, recorded.Output).Should().BeTrue(
            "the output should match the recording, but was {0}", execution.Output?.ToJsonString());
        var sentBody = _shop.LogEntries.Single().RequestMessage!.Body;
        JsonNode.DeepEquals(string.IsNullOrEmpty(sentBody) ? null : JsonNode.Parse(sentBody), recorded.RequestBody).Should().BeTrue(
            "the request body should match the recording, but was {0}", sentBody);
        CanonicalJson.Bind(execution.Output, OperationContracts.Get(operationKey).OutputType).IsSuccess.Should().BeTrue();
    }
}
