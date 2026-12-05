using System.Text.Json.Nodes;
using UcpIntegrator.Application.Ap2;

namespace UcpIntegrator.Application.UnitTests.Ap2;

public sealed class SdJwtTests
{
    [Theory]
    // RFC 9901 §4.2.1 and §4.2.2: an object property and an array element disclosure, and their SHA-256 digests.
    [InlineData("WyJfMjZiYzRMVC1hYzZxMktJNmNCVzVlcyIsICJmYW1pbHlfbmFtZSIsICJNw7ZiaXVzIl0", "X9yH0Ajrdm1Oij4tWso9UzzKJvPoDxwmuEcO3XAdRC0")]
    [InlineData("WyJsa2x4RjVqTVlsR1RQVW92TU5JdkNBIiwgIkZSIl0", "w0I8EKcdCtUPkGCNUrfwVp2xEgNjtoIDlOxc9-PlOhs")]
    public void Rfc9901_DisclosureDigests(string disclosure, string digest) =>
        SdJwt.Hash(disclosure, "sha-256").Should().Be(digest);

    [Fact]
    public void Resolve_RevealsObjectAndArrayDisclosures_AndDropsUndisclosedElements()
    {
        const string name = "WyJfMjZiYzRMVC1hYzZxMktJNmNCVzVlcyIsICJmYW1pbHlfbmFtZSIsICJNw7ZiaXVzIl0";
        const string country = "WyJsa2x4RjVqTVlsR1RQVW92TU5JdkNBIiwgIkZSIl0";
        var token = SdJwt.Parse($"eyJhbGciOiJFUzI1NiJ9.e30.c2ln~{name}~{country}~")!;
        var payload = new JsonObject
        {
            ["_sd"] = new JsonArray("X9yH0Ajrdm1Oij4tWso9UzzKJvPoDxwmuEcO3XAdRC0", "decoy"),
            ["nationalities"] = new JsonArray(
                new JsonObject { ["..."] = "w0I8EKcdCtUPkGCNUrfwVp2xEgNjtoIDlOxc9-PlOhs" },
                new JsonObject { ["..."] = "undisclosed" }),
        };

        var resolved = token.Resolve(payload, out var problem);

        problem.Should().BeNull();
        JsonNode.DeepEquals(resolved, JsonNode.Parse("""{"nationalities":["FR"],"family_name":"Möbius"}""")).Should().BeTrue();
    }

    [Fact]
    public void Resolve_RefusesADisclosureNothingReferences()
    {
        var token = SdJwt.Parse("eyJhbGciOiJFUzI1NiJ9.e30.c2ln~WyJsa2x4RjVqTVlsR1RQVW92TU5JdkNBIiwgIkZSIl0~")!;

        token.Resolve([], out var problem).Should().BeNull();
        problem.Should().Contain("none of its claims");
    }

    [Fact]
    public void Resolve_RefusesADisclosureThatOverwritesAClaim()
    {
        var token = SdJwt.Parse("eyJhbGciOiJFUzI1NiJ9.e30.c2ln~WyJfMjZiYzRMVC1hYzZxMktJNmNCVzVlcyIsICJmYW1pbHlfbmFtZSIsICJNw7ZiaXVzIl0~")!;
        var payload = new JsonObject { ["family_name"] = "Doe", ["_sd"] = new JsonArray("X9yH0Ajrdm1Oij4tWso9UzzKJvPoDxwmuEcO3XAdRC0") };

        token.Resolve(payload, out var problem).Should().BeNull();
        problem.Should().Contain("family_name");
    }

    [Fact]
    public void SplitChain_RestoresTheTrailingTildeJoiningStrips() =>
        SdJwt.SplitChain("r.r.r~d1~~h.h.h~d2~").Should().Equal("r.r.r~d1~", "h.h.h~d2~");
}
