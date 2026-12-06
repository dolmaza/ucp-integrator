using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Email;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Infrastructure.Email;
using UcpIntegrator.Infrastructure.Sms;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Email;

/// <summary>The Brevo adapter against a stand-in for <c>POST /v3/smtp/email</c>.</summary>
public sealed class BrevoEmailSenderTests : IDisposable
{
    private const string Path = "/v3/smtp/email";

    private static readonly EmailMessage Message = new(
        "nino@example.ge", "no-reply@shop.ge", "TestShop", "TestShop: your confirmation code is 123456", "Confirmation code: 123456", "link_code");

    private readonly WireMockServer _brevo = WireMockServer.Start();
    private readonly Vault _vault = new();

    [Fact]
    public async Task AnEmail_IsSentAsPlainTextWithTheKey_AndTheMessageIdComesBack()
    {
        _vault.Key = "xkeysib-test";
        _brevo.Given(Request.Create().WithPath(Path).UsingPost().WithHeader("api-key", "xkeysib-test"))
            .RespondWith(Response.Create().WithStatusCode(201).WithBodyAsJson(new { messageId = "<202612061200.1234@smtp-relay.mailin.fr>" }));

        var sent = await Sender().SendAsync(Message, CancellationToken.None);

        sent.IsSuccess.Should().BeTrue();
        sent.Value.Reference.Should().Be("<202612061200.1234@smtp-relay.mailin.fr>");
        var body = JsonNode.Parse(_brevo.LogEntries.Single().RequestMessage!.Body!)!;
        body["sender"]!["email"]!.GetValue<string>().Should().Be("no-reply@shop.ge");
        body["sender"]!["name"]!.GetValue<string>().Should().Be("TestShop");
        body["to"]!.AsArray().Should().ContainSingle().Which!["email"]!.GetValue<string>().Should().Be("nino@example.ge");
        body["subject"]!.GetValue<string>().Should().Be(Message.Subject);
        body["textContent"]!.GetValue<string>().Should().Be(Message.Text);
        body["htmlContent"].Should().BeNull();
        body["tags"]!.AsArray().Should().ContainSingle().Which!.GetValue<string>().Should().Be("link_code");
    }

    [Fact]
    public async Task WithoutAKey_NothingIsSent()
    {
        var sender = Sender();

        (await sender.IsReadyAsync(CancellationToken.None)).Should().BeFalse();
        (await sender.SendAsync(Message, CancellationToken.None)).Error.Should().Be(EmailErrors.NotConfigured);
        _brevo.LogEntries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(400, "Email.Rejected")]
    [InlineData(401, "Email.Unavailable")]
    [InlineData(429, "Email.Unavailable")]
    [InlineData(500, "Email.Unavailable")]
    public async Task ARefusal_IsReported(int status, string code)
    {
        _vault.Key = "xkeysib-test";
        _brevo.Given(Request.Create().WithPath(Path).UsingPost())
            .RespondWith(Response.Create().WithStatusCode(status).WithBodyAsJson(new { code = "invalid_parameter", message = "Sender not verified" }));

        (await Sender().SendAsync(Message, CancellationToken.None)).Error.Code.Should().Be(code);
    }

    public void Dispose() => _brevo.Dispose();

    private BrevoEmailSender Sender() => new(
        new Clients(), _vault, Options.Create(new SmsOptions { BrevoBaseUrl = new Uri(_brevo.Url!) }), NullLogger<BrevoEmailSender>.Instance);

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
