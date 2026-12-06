using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.Infrastructure.Sms;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Sms;

/// <summary>The Brevo adapter against a stand-in for <c>POST /v3/transactionalSMS/sms</c>.</summary>
public sealed class BrevoSmsSenderTests : IDisposable
{
    private const string Path = "/v3/transactionalSMS/sms";

    private readonly WireMockServer _brevo = WireMockServer.Start();
    private readonly Vault _vault = new();

    [Fact]
    public async Task AText_IsSentWithTheKey_AndTheReferenceComesBack()
    {
        _vault.Key = "xkeysib-test";
        _brevo.Given(Request.Create().WithPath(Path).UsingPost().WithHeader("api-key", "xkeysib-test"))
            .RespondWith(Response.Create().WithStatusCode(201).WithBodyAsJson(new { reference = "ab1cde2fgh3i4jklmno", messageId = 1511882900176220 }));

        var sent = await Sender().SendAsync(new SmsMessage("+995555123456", "TestShop", "კოდი: 123456", "otp"), CancellationToken.None);

        sent.IsSuccess.Should().BeTrue();
        sent.Value.Reference.Should().Be("ab1cde2fgh3i4jklmno");
        var body = JsonNode.Parse(_brevo.LogEntries.Single().RequestMessage!.Body!)!;
        body["recipient"]!.GetValue<string>().Should().Be("995555123456");
        body["sender"]!.GetValue<string>().Should().Be("TestShop");
        body["type"]!.GetValue<string>().Should().Be("transactional");
        body["tag"]!.GetValue<string>().Should().Be("otp");
        body["unicodeEnabled"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task WithoutAKey_NothingIsSent()
    {
        var sender = Sender();

        (await sender.IsReadyAsync(CancellationToken.None)).Should().BeFalse();
        (await sender.SendAsync(new SmsMessage("+995555123456", "TestShop", "hi", "test"), CancellationToken.None)).Error.Should().Be(SmsErrors.NotConfigured);
        _brevo.LogEntries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(400, "Sms.Rejected")]
    [InlineData(402, "Sms.Unavailable")]
    [InlineData(429, "Sms.Unavailable")]
    [InlineData(500, "Sms.Unavailable")]
    public async Task ARefusal_IsReported(int status, string code)
    {
        _vault.Key = "xkeysib-test";
        _brevo.Given(Request.Create().WithPath(Path).UsingPost())
            .RespondWith(Response.Create().WithStatusCode(status).WithBodyAsJson(new { code = "invalid_parameter", message = "Invalid sender" }));

        var sent = await Sender().SendAsync(new SmsMessage("+995555123456", "TestShop", "hi", "test"), CancellationToken.None);

        sent.Error.Code.Should().Be(code);
    }

    public void Dispose() => _brevo.Dispose();

    private BrevoSmsSender Sender() => new(
        new Clients(), _vault, Options.Create(new SmsOptions { BrevoBaseUrl = new Uri(_brevo.Url!) }), NullLogger<BrevoSmsSender>.Instance);

    private sealed class Clients : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class Vault : IKeyVault
    {
        public string? Key { get; set; }

        public Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken) => Task.FromResult(name == "brevo-api-key" ? Key : null);

        public Task<ConnectorSecret?> GetConnectorSecretAsync(string name, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SetSecretAsync(string name, string value, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> BindSecretAsync(string name, IReadOnlyList<string> allowedHosts, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<bool> DeleteSecretAsync(string name, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<SecretMetadata>> ListSecretsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
