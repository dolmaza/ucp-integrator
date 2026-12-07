using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Auth;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors.Engine;

public sealed class OperationExecutorTests : IDisposable
{
    private const string Secret = "s3cr3t-value-123";

    private readonly WireMockServer _platform = WireMockServer.Start();
    private readonly EngineHost _engine = new();

    public OperationExecutorTests() => _engine.Vault.Set("shop-key", Secret);

    public void Dispose()
    {
        _engine.Dispose();
        _platform.Stop();
        _platform.Dispose();
    }

    [Fact]
    public async Task Execute_RendersTheRequestAndMapsTheResponse()
    {
        _platform.Given(Request.Create().WithPath("/api/orders/42").UsingGet().WithParam("lang", "ka"))
            .RespondWith(Response.Create().WithBodyAsJson(new { id = 42, state = "done", total = 12.5, currency = "GEL" }));
        var definition = Definition(new OperationDefinition
        {
            Path = "/orders/{{ input.orderRef }}",
            Query = new Dictionary<string, string> { ["lang"] = "{{ vars.lang }}", ["empty"] = "{{ input.nothing }}" },
            Response = Fields(("ref", "$.id"), ("status", "$.state")),
        }) with { Variables = new Dictionary<string, string> { ["lang"] = "ka" } };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet, new JsonObject { ["orderRef"] = "42" });

        execution.Failure.Should().BeNull();
        execution.Output!.ToJsonString().Should().Be("""{"ref":42,"status":"done"}""");
        execution.Exchange!.Request.Url.Should().EndWith("/api/orders/42?lang=ka");
        execution.Exchange.Response!.Status.Should().Be(200);
    }

    [Fact]
    public async Task Execute_SendsJsonBodies()
    {
        _platform.Given(Request.Create().WithPath("/api/carts").UsingPost()
                .WithHeader("Content-Type", "application/json*")
                .WithBody(new WireMock.Matchers.JsonMatcher("""{ "currency": "GEL", "note": null }""")))
            .RespondWith(Response.Create().WithBodyAsJson(new { token = "c_1" }));
        var definition = Definition(new OperationDefinition
        {
            Method = "POST",
            Path = "/carts",
            Body = """{ "currency": {{ input.currency | object.to_json }}, "note": {{ input.note | object.to_json }} }""",
            Response = Fields(("ref", "$.token")),
        });

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.CartCreate, new JsonObject { ["currency"] = "GEL" });

        execution.Output!.ToJsonString().Should().Be("""{"ref":"c_1"}""");
    }

    [Fact]
    public async Task Execute_MappingsReadResponseHeaders_ByLowerCaseName()
    {
        // A WooCommerce Store API cart is named only by the Cart-Token response header.
        _platform.Given(Request.Create().WithPath("/api/cart").UsingGet())
            .RespondWith(Response.Create().WithHeader("Cart-Token", "eyJ.cart.token").WithHeader("Content-Type", "application/json").WithBodyAsJson(new { items = Array.Empty<object>() }));
        var definition = Definition(new OperationDefinition
        {
            Path = "/cart",
            Response = new FieldMapping
            {
                Fields = new Dictionary<string, FieldMapping>
                {
                    ["ref"] = new() { Template = "{{ headers['cart-token'] }}" },
                    ["type"] = new() { Template = "{{ headers['content-type'] }}" },
                },
            },
        });

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.CartCreate);

        execution.Failure.Should().BeNull();
        execution.Output!["ref"]!.GetValue<string>().Should().Be("eyJ.cart.token");
        execution.Output["type"]!.GetValue<string>().Should().StartWith("application/json");
    }

    [Fact]
    public async Task Execute_ApiKeyInAHeader_IsSentAndRedactedFromTheTrace()
    {
        _platform.Given(Request.Create().WithPath("/api/ping").WithHeader("X-Api-Key", Secret))
            .RespondWith(Response.Create().WithBodyAsJson(new { echo = Secret }));
        var definition = Ping() with { Auth = new() { Scheme = AuthScheme.ApiKey, SecretRef = "shop-key", HeaderName = "X-Api-Key" } };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure.Should().BeNull();
        execution.Exchange!.Request.Headers["X-Api-Key"].Should().Be(SecretRedactor.Mask);
        execution.Exchange.Response!.Body.Should().NotContain(Secret);
    }

    [Fact]
    public async Task Execute_ApiKeyInTheQuery_IsSentAndRedactedFromTheTrace()
    {
        _platform.Given(Request.Create().WithPath("/api/ping").WithParam("key", Secret))
            .RespondWith(Response.Create().WithBodyAsJson(new { ok = true }));
        var definition = Ping() with { Auth = new() { Scheme = AuthScheme.ApiKey, SecretRef = "shop-key", QueryParameter = "key" } };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure.Should().BeNull();
        execution.Exchange!.Request.Url.Should().NotContain(Secret);
    }

    [Theory]
    [InlineData(AuthScheme.ApiKey)]
    [InlineData(AuthScheme.Basic)]
    [InlineData(AuthScheme.Hmac)]
    public async Task Execute_ASecretBoundToAnotherHost_IsNeitherSentNorSignedWith(AuthScheme scheme)
    {
        // Whoever edits a connector picks its base URL and its secret: the secret's own binding is what keeps a draft
        // pointed at another server from being handed it.
        _engine.Vault.Set("shop-key", Secret, "shop.example");
        var definition = Ping() with
        {
            Auth = new()
            {
                Scheme = scheme, SecretRef = "shop-key", HeaderName = "X-Key", Username = "ck", PayloadTemplate = "{{ method }}{{ path }}",
            },
        };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure!.Code.Should().Be(RequestAuthenticator.SecretNotBoundCode);
        _platform.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_OutsideDevelopment_ASecretIsNotSentOverPlainHttp()
    {
        // The binding names a host, not a scheme: a draft switched from https to http would send the secret in the clear.
        using var engine = new EngineHost(allowPrivateNetworks: false);
        engine.Vault.Set("shop-key", Secret, new Uri(_platform.Url!).Authority);
        var definition = Ping() with { Auth = new() { Scheme = AuthScheme.ApiKey, SecretRef = "shop-key", HeaderName = "X-Api-Key" } };

        var execution = await engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure!.Code.Should().Be(RequestAuthenticator.InsecureDestinationCode);
        _platform.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_OAuth2_DoesNotSendTheClientSecretToATokenUrlOnAnUnboundHost()
    {
        using var elsewhere = WireMockServer.Start();
        _engine.Vault.Set("shop-key", Secret, new Uri(_platform.Url!).Authority);
        var definition = Ping() with
        {
            AllowedUrls = [elsewhere.Url!],
            Auth = new() { Scheme = AuthScheme.OAuth2ClientCredentials, SecretRef = "shop-key", ClientId = "c", TokenUrl = $"{elsewhere.Url}/oauth/token" },
        };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure!.Code.Should().Be(RequestAuthenticator.SecretNotBoundCode);
        elsewhere.LogEntries.Should().BeEmpty();
        _platform.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_BasicAuth_SendsTheEncodedCredentials()
    {
        var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"ck_shop:{Secret}"));
        _platform.Given(Request.Create().WithPath("/api/ping").WithHeader("Authorization", expected))
            .RespondWith(Response.Create().WithBodyAsJson(new { ok = true }));
        var definition = Ping() with { Auth = new() { Scheme = AuthScheme.Basic, SecretRef = "shop-key", Username = "ck_shop" } };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure.Should().BeNull();
        execution.Exchange!.Request.Headers["Authorization"].Should().Be(SecretRedactor.Mask);
    }

    [Fact]
    public async Task Execute_OAuth2ClientCredentials_FetchesATokenOnceAndReusesIt()
    {
        _platform.Given(Request.Create().WithPath("/oauth/token").UsingPost().WithBody(b => b!.Contains("grant_type=client_credentials", StringComparison.Ordinal)))
            .RespondWith(Response.Create().WithBodyAsJson(new { access_token = "tok-1", expires_in = 3600 }));
        _platform.Given(Request.Create().WithPath("/api/ping").WithHeader("Authorization", "Bearer tok-1"))
            .RespondWith(Response.Create().WithBodyAsJson(new { ok = true }));
        var definition = Ping() with
        {
            AllowedUrls = [$"{_platform.Url}/oauth/"],
            Auth = new() { Scheme = AuthScheme.OAuth2ClientCredentials, SecretRef = "shop-key", ClientId = "client-1", TokenUrl = $"{_platform.Url}/oauth/token" },
        };

        var first = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);
        var second = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        first.Failure.Should().BeNull();
        second.Failure.Should().BeNull();
        _platform.LogEntries.Count(e => e.RequestMessage!.Path == "/oauth/token").Should().Be(1);
    }

    [Fact]
    public async Task Execute_OAuth2_ReportsAnUnusableTokenEndpoint()
    {
        _platform.Given(Request.Create().WithPath("/oauth/token")).RespondWith(Response.Create().WithBody("<html>login</html>"));
        var definition = Ping() with
        {
            AllowedUrls = [$"{_platform.Url}/oauth/"],
            Auth = new() { Scheme = AuthScheme.OAuth2ClientCredentials, SecretRef = "shop-key", ClientId = "c", TokenUrl = $"{_platform.Url}/oauth/token" },
        };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure!.Code.Should().Be(OAuth2TokenCache.ErrorCode);
    }

    [Fact]
    public async Task Execute_Hmac_SignsThePayloadTemplate()
    {
        _platform.Given(Request.Create().WithPath("/api/ping")).RespondWith(Response.Create().WithBodyAsJson(new { ok = true }));
        var definition = Ping() with
        {
            Auth = new()
            {
                Scheme = AuthScheme.Hmac,
                SecretRef = "shop-key",
                HeaderName = "X-Signature",
                TimestampHeader = "X-Timestamp",
                PayloadTemplate = "{{ timestamp }}.{{ method }}.{{ path }}",
            },
        };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure.Should().BeNull();
        var sent = _platform.LogEntries.Single().RequestMessage!;
        var timestamp = sent.Headers!["X-Timestamp"].Single();
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes($"{timestamp}.GET./api/ping")));
        sent.Headers["X-Signature"].Single().Should().Be(expected);
    }

    [Fact]
    public async Task Execute_WithoutTheSecret_FailsBeforeCallingThePlatform()
    {
        var definition = Ping() with { Auth = new() { Scheme = AuthScheme.ApiKey, SecretRef = "missing", HeaderName = "X-Api-Key" } };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure!.Code.Should().Be(RequestAuthenticator.MissingSecretCode);
        _platform.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_MapsPlatformErrorsThroughTheRules()
    {
        _platform.Given(Request.Create().WithPath("/api/ping"))
            .RespondWith(Response.Create().WithStatusCode(409).WithBodyAsJson(new { code = "insufficient_stock", message = "Only 1 left." }));
        var definition = Ping(errors:
        [
            new() { Status = "409", When = new() { Path = "$.code", Operator = ConditionOperator.EqualTo, Value = "insufficient_stock" }, Code = CanonicalErrorCode.OutOfStock, Message = "{{ root.message }}" },
        ]);

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure.Should().Be(new OperationFailure(FailureStage.Platform, "outOfStock", "Only 1 left."));
    }

    [Fact]
    public async Task Execute_GivesUpAfterTheOperationTimeout()
    {
        _platform.Given(Request.Create().WithPath("/api/ping"))
            .RespondWith(Response.Create().WithDelay(TimeSpan.FromSeconds(3)).WithBodyAsJson(new { ok = true }));
        var definition = Ping() with { TimeoutSeconds = 1 };

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure!.Should().BeEquivalentTo(new { Stage = FailureStage.Transport, Code = "Transport.Timeout" });
    }

    [Fact]
    public async Task Execute_RefusesOversizedResponses()
    {
        using var engine = new EngineHost(maxResponseBytes: 1024);
        _platform.Given(Request.Create().WithPath("/api/ping")).RespondWith(Response.Create().WithBody(new string('x', 4096)));

        var execution = await engine.ExecuteAsync(Ping(), OperationKeys.OrderGet);

        execution.Failure!.Code.Should().Be("Transport.ResponseTooLarge");
    }

    [Fact]
    public async Task Execute_RefusesUrlsOutsideTheAllowList()
    {
        var definition = Definition(new OperationDefinition { Path = "https://elsewhere.example/steal", Response = Fields(("ref", "$.id")) });

        var execution = await _engine.ExecuteAsync(definition, OperationKeys.OrderGet);

        execution.Failure!.Stage.Should().Be(FailureStage.Request);
        _platform.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_RefusesPrivateNetworksUnlessAllowed()
    {
        using var engine = new EngineHost(allowPrivateNetworks: false);
        _platform.Given(Request.Create().WithPath("/api/ping")).RespondWith(Response.Create().WithBodyAsJson(new { ok = true }));

        var execution = await engine.ExecuteAsync(Ping(), OperationKeys.OrderGet);

        execution.Failure!.Stage.Should().Be(FailureStage.Transport);
        _platform.LogEntries.Should().BeEmpty();
    }

    [Fact]
    public async Task Execute_ReportsNonJsonResponses()
    {
        _platform.Given(Request.Create().WithPath("/api/ping")).RespondWith(Response.Create().WithBody("<html>maintenance</html>"));

        var execution = await _engine.ExecuteAsync(Ping(), OperationKeys.OrderGet);

        execution.Failure!.Stage.Should().Be(FailureStage.Mapping);
    }

    private ConnectorDefinition Ping(IReadOnlyList<ErrorRule>? errors = null) =>
        Definition(new OperationDefinition { Path = "/ping", Response = Fields(("ref", "$.ok")), Errors = errors ?? [] });

    private ConnectorDefinition Definition(OperationDefinition operation) => new()
    {
        BaseUrl = $"{_platform.Url}/api",
        Operations = new Dictionary<string, OperationDefinition> { [OperationKeys.OrderGet] = operation, [OperationKeys.CartCreate] = operation },
    };

    private static FieldMapping Fields(params (string Name, string Path)[] fields) => new()
    {
        Fields = fields.ToDictionary(f => f.Name, f => new FieldMapping { Path = f.Path }),
    };
}
