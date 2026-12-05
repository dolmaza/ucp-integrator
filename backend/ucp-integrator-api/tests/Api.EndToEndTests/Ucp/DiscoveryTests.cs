using System.Net;
using System.Text.Json.Nodes;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

[Collection(UcpApiTestGroup.Name)]
public sealed class DiscoveryTests(UcpApiFactory factory)
{
    [Fact]
    public async Task Profile_AdvertisesWhatTheLiveConnectorCanCarry()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/.well-known/ucp");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl!.Public.Should().BeTrue();
        response.Headers.CacheControl.MaxAge.Should().Be(TimeSpan.FromMinutes(5));
        var profile = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        profile.ShouldConform(UcpSchemas.Profile);

        var ucp = profile["ucp"]!;
        ucp["version"].Str().Should().Be("2026-08-25");
        ucp["services"]!["dev.ucp.shopping"]!.AsArray().Select(s => (s!["transport"].Str(), s["endpoint"].Str())).Should().Equal(
            ("rest", "https://agents.shop.test/ucp/v1"), ("mcp", "https://agents.shop.test/ucp/mcp"));
        ucp["capabilities"]!.AsObject().Select(c => c.Key).Should().BeEquivalentTo(
            "dev.ucp.shopping.checkout", "dev.ucp.shopping.cart", "dev.ucp.shopping.catalog.search", "dev.ucp.shopping.catalog.lookup",
            "dev.ucp.shopping.order", "dev.ucp.shopping.fulfillment", "dev.ucp.shopping.discount",
            "com.ucpintegration.shopping.buyer_identity", "com.ucpintegration.shopping.address_details", "dev.ucp.common.payment.ap2_mandate");
        ucp["capabilities"]!["dev.ucp.common.payment.ap2_mandate"]![0]!["config"]!["vp_formats_supported"]!["dc+sd-jwt"].Should().NotBeNull();
        // Payment tests may switch more paths on; these two are on by default.
        ucp["payment_handlers"]!.AsObject().Select(h => h.Key).Should().Contain(
            ["com.ucpintegration.payment.hosted_page", "com.ucpintegration.payment.cash_on_delivery"]);
        ucp["capabilities"]!["dev.ucp.shopping.discount"]![0]!["extends"]!.AsArray().Select(e => e.Str())
            .Should().Equal("dev.ucp.shopping.checkout", "dev.ucp.shopping.cart");
        ucp["capabilities"]!["com.ucpintegration.shopping.buyer_identity"]![0]!["schema"].Str()
            .Should().StartWith("https://ucpintegration.com/ucp/");
    }

    [Fact]
    public async Task Profile_AnswersNotModifiedForItsETag()
    {
        using var client = factory.CreateClient();
        using var first = await client.GetAsync("/.well-known/ucp");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/ucp");
        request.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var second = await client.SendAsync(request);

        second.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task Request_WithoutUcpAgent_IsRefusedAsAnInvalidProfileUrl()
    {
        using var client = factory.CreateClient();

        var (response, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", new { query = "wine" });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        body["code"].Str().Should().Be("invalid_profile_url");
    }

    [Fact]
    public async Task Request_FromAnUnreachableProfile_FailsTheDependency()
    {
        using var client = factory.CreateAgentClient(AgentProfiles.Missing);

        var (response, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", new { query = "wine" });

        response.StatusCode.Should().Be((HttpStatusCode)424);
        body["code"].Str().Should().Be("profile_unreachable");
    }

    [Fact]
    public async Task Request_FromAnotherProtocolVersion_IsUnsupported()
    {
        using var client = factory.CreateAgentClient(AgentProfiles.OldVersion);

        var (response, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", new { query = "wine" });

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        body["code"].Str().Should().Be("version_unsupported");
    }

    [Fact]
    public async Task Request_ForACapabilityTheAgentLacks_IsIncompatible()
    {
        using var client = factory.CreateAgentClient(AgentProfiles.CatalogOnly);

        var (response, body) = await client.PostJsonAsync("/ucp/v1/checkout-sessions", new { line_items = new[] { new { item = new { id = "101" }, quantity = 1 } } });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.ShouldConform(UcpSchemas.ErrorResponse);
        body["messages"]![0]!["code"].Str().Should().Be("capabilities_incompatible");
    }

    [Fact]
    public async Task Response_EchoesTheRequestId()
    {
        using var client = factory.CreateAgentClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/ucp/v1/catalog/search") { Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Add("Request-Id", "req-123");

        using var response = await client.SendAsync(request);

        response.Headers.GetValues("Request-Id").Should().Equal("req-123");
    }
}
