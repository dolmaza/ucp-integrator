using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Domain.UnitTests.Linking;

public sealed class OAuthClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static OAuthClient Client(params string[] uris) =>
        OAuthClient.Register(AgentId.New(), "Assistant", uris, confidential: false, secretHash: null, Now).Value;

    [Fact]
    public void ARedirectUri_MustMatchExactly()
    {
        var client = Client("https://assistant.test/callback");

        client.AllowsRedirect("https://assistant.test/callback").Should().BeTrue();
        client.AllowsRedirect("https://assistant.test/callback/").Should().BeFalse();
        client.AllowsRedirect("https://assistant.test/callback?x=1").Should().BeFalse();
        client.AllowsRedirect("https://ASSISTANT.test/callback").Should().BeFalse();
        client.AllowsRedirect("https://evil.test/callback").Should().BeFalse();
        client.AllowsRedirect(null).Should().BeFalse();
    }

    [Fact]
    public void ALoopbackRedirectUri_MayUseAnyPort()
    {
        var client = Client("http://127.0.0.1/callback");

        client.AllowsRedirect("http://127.0.0.1:53124/callback").Should().BeTrue();
        client.AllowsRedirect("http://127.0.0.1:53124/other").Should().BeFalse();
        client.AllowsRedirect("http://localhost:53124/callback").Should().BeFalse();
    }

    [Theory]
    [InlineData("http://assistant.test/callback")]
    [InlineData("https://assistant.test/callback#fragment")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a uri")]
    public void AnUnsafeRedirectUri_IsRefused(string uri) =>
        OAuthClient.Register(AgentId.New(), "Assistant", [uri], confidential: false, secretHash: null, Now).Error
            .Should().Be(IdentityLinkingErrors.RedirectUrisInvalid);

    [Fact]
    public void AnAppSchemeRedirectUri_IsAccepted() =>
        Client("com.example.assistant:/oauth").AllowsRedirect("com.example.assistant:/oauth").Should().BeTrue();

    [Fact]
    public void APublicClient_HasNoSecretToRotate()
    {
        var client = Client("https://assistant.test/callback");

        client.RotateSecret("hash", Now).Error.Should().Be(IdentityLinkingErrors.ClientNotConfidential);
    }
}
