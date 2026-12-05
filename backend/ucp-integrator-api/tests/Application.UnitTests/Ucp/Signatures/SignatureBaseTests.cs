using UcpIntegrator.Application.Ucp.Http;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Application.UnitTests.Ucp.Signatures;

public sealed class SignatureBaseTests
{
    private const string Digest = "sha-512=:WZDPaVn/7XgHaAy8pmojAkGWoRx2UFChF41A2svX+TaPm+AbwAgBWnrIiYllu7BNNyealdVLvRwEmTHWXvJwew==:";

    /// <summary>The example of RFC 9421 §2.5.</summary>
    [Fact]
    public void Build_MatchesTheRfc9421Example()
    {
        var request = Request(("content-digest", Digest), ("content-length", "18"), ("content-type", "application/json"));
        StructuredFields.TryParseItem(
            "(\"@method\" \"@authority\" \"@path\" \"content-digest\" \"content-length\" \"content-type\");created=1618884473;keyid=\"test-key-rsa-pss\"",
            out var input).Should().BeTrue();

        SignatureBase.TryBuild(request, input, out var signatureBase, out _).Should().BeTrue();

        signatureBase.Should().Be(
            "\"@method\": POST\n" +
            "\"@authority\": example.com\n" +
            "\"@path\": /foo\n" +
            $"\"content-digest\": {Digest}\n" +
            "\"content-length\": 18\n" +
            "\"content-type\": application/json\n" +
            "\"@signature-params\": (\"@method\" \"@authority\" \"@path\" \"content-digest\" \"content-length\" \"content-type\");created=1618884473;keyid=\"test-key-rsa-pss\"");
    }

    [Fact]
    public void Build_TakesOneDictionaryMemberWithTheKeyParameter()
    {
        var request = Request(("signature-agent", "sig1=\"https://agent.example/.well-known/ucp\";type=jwks_uri, other=\"x\""));
        StructuredFields.TryParseItem("(\"signature-agent\";key=\"sig1\");keyid=\"k\"", out var input).Should().BeTrue();

        SignatureBase.TryBuild(request, input, out var signatureBase, out _).Should().BeTrue();

        signatureBase.Should().StartWith("\"signature-agent\";key=\"sig1\": \"https://agent.example/.well-known/ucp\";type=jwks_uri\n");
    }

    [Theory]
    [InlineData("(\"content-type\");keyid=\"k\"", "missing")]
    [InlineData("(\"@method\" \"@method\");keyid=\"k\"", "twice")]
    [InlineData("(\"@unknown\");keyid=\"k\"", "not available")]
    [InlineData("(\"Content-Digest\");keyid=\"k\"", "lower-case")]
    public void Build_RefusesWhatCannotBeSigned(string signatureInput, string reason)
    {
        StructuredFields.TryParseItem(signatureInput, out var input).Should().BeTrue();

        SignatureBase.TryBuild(Request(), input, out _, out var failure).Should().BeFalse();

        failure.Should().Contain(reason);
    }

    [Fact]
    public void Query_IsQuestionMarkPrefixed()
    {
        var request = Request() with { Query = "a=1&b=2" };
        StructuredFields.TryParseItem("(\"@query\" \"@target-uri\");keyid=\"k\"", out var input).Should().BeTrue();

        SignatureBase.TryBuild(request, input, out var signatureBase, out _).Should().BeTrue();

        signatureBase.Should().StartWith("\"@query\": ?a=1&b=2\n\"@target-uri\": https://example.com/foo?a=1&b=2\n");
    }

    private static HttpMessageView Request(params (string Name, string Value)[] headers) => new()
    {
        Method = "POST",
        Scheme = "https",
        Authority = "example.com",
        Path = "/foo",
        Headers = headers.ToDictionary(h => h.Name, IReadOnlyList<string> (h) => [h.Value], StringComparer.OrdinalIgnoreCase),
    };
}
