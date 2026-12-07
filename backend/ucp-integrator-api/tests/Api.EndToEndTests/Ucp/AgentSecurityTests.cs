using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;
using UcpIntegrator.Application.Ucp.Http;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>The gateway under the secure defaults: signed requests only, first-time agents held for approval.</summary>
[Collection(SecuredUcpApiTestGroup.Name)]
public sealed class AgentSecurityTests(SecuredUcpApiFactory factory)
{
    private static readonly object Search = new { query = "wine" };

    [Fact]
    public async Task AnUnsignedRequest_IsRefused_WithAChallenge()
    {
        using var client = factory.CreateAgentClient();

        var (response, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        body["code"].Str().Should().Be("signature_missing");
        response.Headers.WwwAuthenticate.ToString().Should().Contain("Signature");
    }

    [Fact]
    public async Task AFirstTimeSignedAgent_WaitsForApproval_ThenGetsSignedResponses()
    {
        using var signer = new AgentSigner();
        using var client = SignedClient("first-timer", signer);

        var (pending, pendingBody) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);
        pending.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        pendingBody["code"].Str().Should().Be("profile_not_trusted");

        using var admin = await factory.CreateAdminClientAsync();
        var agent = await FindAgentAsync(admin, "first-timer");
        agent["status"].Str().Should().Be("pendingApproval");
        (await admin.PostAsync($"/admin/agents/{agent["id"].Str()}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        using var response = await client.PostAsJsonAsync("/ucp/v1/catalog/search", Search);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await ShouldBeSignedByTheBusinessAsync(response);

        var seen = await FindAgentAsync(admin, "first-timer");
        seen["lastAuthMethod"].Str().Should().Be("signature");
    }

    [Fact]
    public async Task AnOriginPastItsEnrolmentCap_IsNotEnrolledAgain()
    {
        // An agent is its exact profile URL: without a cap one origin fills the approval queue by varying it.
        await using var capped = factory.WithWebHostBuilder(b => b.UseSetting("Ucp:MaxDiscoveredAgentsPerOrigin", "0"));
        using var signer = new AgentSigner();
        factory.Agents.ServeWithKeys("one-too-many", signer.Jwk);
        using var client = capped.CreateDefaultClient(signer);
        client.DefaultRequestHeaders.Add("UCP-Agent", $"profile=\"{factory.Agents.UrlOf("one-too-many")}\"");

        var (response, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        body["code"].Str().Should().Be("profile_not_trusted");
        body["content"].Str().Should().Contain("register this agent");
        using var admin = await factory.CreateAdminClientAsync();
        var agents = (await admin.GetFromJsonAsync<JsonArray>("/admin/agents"))!;
        agents.Should().NotContain(a => a!["profileUrl"].Str() == factory.Agents.UrlOf("one-too-many"));
    }

    [Fact]
    public async Task ThePaymentReturnPage_IsLimitedPerAddress()
    {
        // Security review L7: anyone with a checkout id could call it without limit, and each call for a checkout
        // awaiting payment reads the order from the platform.
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:Auth:PaymentReturnPermitLimit", "2"));
        using var client = limited.CreateClient();
        var page = $"{UcpIntegrator.Application.Ucp.GatewayRoutes.PaymentReturnPath}/chk_{Guid.NewGuid():N}";

        for (var i = 0; i < 2; i++)
        {
            (await client.GetAsync(page)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        (await client.GetAsync(page)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task TooManyCallsFromOneAddress_AreRefusedBeforeAnyProfileIsFetched()
    {
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:Auth:UcpPermitLimit", "2"));
        using var client = limited.CreateClient();
        client.DefaultRequestHeaders.Add("UCP-Agent", $"profile=\"{factory.Agents.UrlOf("never-served")}\"");

        for (var i = 0; i < 2; i++)
        {
            (await client.PostJsonAsync("/ucp/v1/catalog/search", Search)).Response.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        }

        client.DefaultRequestHeaders.Add("Request-Id", "req-refused-1");
        var (rest, restBody) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);
        rest.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        restBody["code"].Str().Should().Be("rate_limited");
        rest.Headers.RetryAfter.Should().NotBeNull();
        rest.Headers.GetValues("Request-Id").Should().Equal("req-refused-1");

        // REST and MCP spend the one budget.
        using var mcp = await client.PostAsJsonAsync("/ucp/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" });
        mcp.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task ASignatureWithoutCreated_IsAccepted_AsUcpSignsByDefault()
    {
        using var signer = new AgentSigner { OmitCreated = true };
        using var client = SignedClient("undated", signer);
        using var admin = await factory.CreateAdminClientAsync();
        await RegisterAsync(admin, "undated");

        var (read, _) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);
        var (created, cart) = await client.PostJsonAsync("/ucp/v1/carts", new { line_items = new[] { new { item = new { id = "101" }, quantity = 1 } } });
        var (unkeyed, refusal) = await client.PostJsonAsync(
            "/ucp/v1/carts", new { line_items = new[] { new { item = new { id = "101" }, quantity = 1 } } }, UcpJsonClient.NoKey);

        read.StatusCode.Should().Be(HttpStatusCode.OK);
        created.StatusCode.Should().Be(HttpStatusCode.Created, cart.ToJsonString());
        // Without created nothing dates the signature, so the key is what keeps a captured request from repeating.
        unkeyed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        refusal["content"].Str().Should().Contain("Idempotency-Key");
    }

    [Fact]
    public async Task ARequestSignedForAnotherHost_DoesNotVerify_WhateverHostItIsSentWith()
    {
        // Security review L1: @authority came from the request's Host, so a request signed for another gateway
        // verified here when sent with that Host. It is now the gateway's configured public address.
        using var signer = new AgentSigner { Authority = "other-merchant.test" };
        using var admin = await factory.CreateAdminClientAsync();
        factory.Agents.ServeWithKeys("host-pinned", signer.Jwk);
        await RegisterAsync(admin, "host-pinned");
        using var client = factory.CreateDefaultClient(new Uri("https://other-merchant.test"), signer);
        client.DefaultRequestHeaders.Add("UCP-Agent", $"profile=\"{factory.Agents.UrlOf("host-pinned")}\"");

        var (refused, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);

        refused.StatusCode.Should().Be(HttpStatusCode.Unauthorized, body.ToJsonString());
        body["code"].Str().Should().Be("signature_invalid");
    }

    [Fact]
    public async Task ABodyChangedAfterSigning_FailsTheDigest()
    {
        using var signer = new AgentSigner { TamperBody = body => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(body).Replace("wine", "beer", StringComparison.Ordinal)) };
        using var client = SignedClient("tampered", signer);

        var (response, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        body["code"].Str().Should().Be("digest_mismatch");
    }

    [Fact]
    public async Task AKeyTheProfileDoesNotPublish_IsNotFound()
    {
        using var signer = new AgentSigner();
        using var client = SignedClient("wrong-kid", signer);
        signer.KeyId = "unpublished";

        var (response, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        body["code"].Str().Should().Be("key_not_found");
    }

    [Fact]
    public async Task AnApiKey_AdmitsItsOwnAgentOnly_UntilRevoked()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var partner = await RegisterAsync(admin, AgentProfiles.Full);
        using var issue = await admin.PostAsJsonAsync($"/admin/agents/{partner}/api-keys", new { label = "ci" });
        issue.StatusCode.Should().Be(HttpStatusCode.Created);
        issue.Headers.CacheControl!.NoStore.Should().BeTrue();
        var issued = (await issue.Content.ReadFromJsonAsync<JsonObject>())!;
        var secret = issued["secret"].Str();

        using var client = factory.CreateAgentClient();
        client.DefaultRequestHeaders.Add("X-API-Key", secret);
        (await client.PostJsonAsync("/ucp/v1/catalog/search", Search)).Response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var impostor = factory.CreateAgentClient(AgentProfiles.CatalogOnly);
        impostor.DefaultRequestHeaders.Add("X-API-Key", secret);
        (await impostor.PostJsonAsync("/ucp/v1/catalog/search", Search)).Body["code"].Str().Should().Be("api_key_invalid");

        (await admin.DeleteAsync($"/admin/agents/{partner}/api-keys/{issued["key"]!["id"].Str()}")).IsSuccessStatusCode.Should().BeTrue();
        var (revoked, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);
        revoked.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        body["code"].Str().Should().Be("api_key_invalid");
    }

    [Fact]
    public async Task AnAgentOverItsRateLimit_IsToldWhenToRetry()
    {
        using var signer = new AgentSigner();
        using var client = SignedClient("chatty", signer);
        using var admin = await factory.CreateAdminClientAsync();
        var id = await RegisterAsync(admin, "chatty");
        (await admin.PutAsJsonAsync($"/admin/agents/{id}", new { revision = 1, name = "Chatty", rateLimitPerMinute = 2 })).EnsureSuccessStatusCode();

        for (var i = 0; i < 2; i++)
        {
            (await client.PostJsonAsync("/ucp/v1/catalog/search", Search)).Response.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var (response, body) = await client.PostJsonAsync("/ucp/v1/catalog/search", Search);
        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        body["code"].Str().Should().Be("rate_limited");
        response.Headers.RetryAfter!.Delta.Should().BePositive();
    }

    [Fact]
    public async Task OverMcp_TheSameAdmissionApplies_ToTheSignedJsonRpcBody()
    {
        using var signer = new AgentSigner();
        using var client = SignedClient("mcp-agent", signer);
        var profile = factory.Agents.UrlOf("mcp-agent");
        JsonObject Search() => new() { ["catalog"] = new JsonObject { ["query"] = "Saperavi" } };

        // Discovery needs no agent.
        (await client.CallAsync("tools/list")).Response.StatusCode.Should().Be(HttpStatusCode.OK);

        var (pending, pendingBody) = await client.ToolAsync(profile, "search_catalog", Search());
        pending.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        pendingBody["error"]!["data"]!["code"].Str().Should().Be("profile_not_trusted");

        using var admin = await factory.CreateAdminClientAsync();
        var agent = await FindAgentAsync(admin, "mcp-agent");
        (await admin.PostAsync($"/admin/agents/{agent["id"].Str()}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var (admitted, body) = await client.ToolAsync(profile, "search_catalog", Search());
        admitted.StatusCode.Should().Be(HttpStatusCode.OK, body.ToJsonString());
        body.Structured()["products"]!.AsArray().Should().NotBeEmpty();
        admitted.Headers.Contains("Signature").Should().BeTrue("MCP answers are signed like REST ones");

        using var unsigned = factory.CreateClient();
        var (refused, refusedBody) = await unsigned.ToolAsync(profile, "search_catalog", Search());
        refused.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        refusedBody["error"]!["code"]!.GetValue<int>().Should().Be(-32000);
        refusedBody["error"]!["data"]!["code"].Str().Should().Be("signature_missing");
        refused.Headers.WwwAuthenticate.ToString().Should().Contain("Signature");

        using var tamperer = new AgentSigner { TamperBody = b => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(b).Replace("Saperavi", "Mukuzani", StringComparison.Ordinal)) };
        factory.Agents.ServeWithKeys("mcp-agent", signer.Jwk, tamperer.Jwk);
        using var tampered = factory.CreateDefaultClient(tamperer);
        var (digest, digestBody) = await tampered.ToolAsync(profile, "search_catalog", Search());
        digest.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        digestBody["error"]!["code"]!.GetValue<int>().Should().Be(-32600);
        digestBody["error"]!["data"]!["code"].Str().Should().Be("digest_mismatch");
    }

    [Fact]
    public async Task SigningKeys_RotateIntoTheProfile_AndOnlyAdminsMayRotate()
    {
        using var integrator = factory.CreateSessionClient();
        var session = await integrator.LoginOrFailAsync("integrator@local.dev");
        integrator.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);
        (await integrator.PostAsync("/admin/signing-keys/rotate", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await integrator.GetAsync("/admin/signing-keys")).StatusCode.Should().Be(HttpStatusCode.OK);

        using var admin = await factory.CreateAdminClientAsync();
        var before = await PublishedKeyIdsAsync();
        using var rotate = await admin.PostAsync("/admin/signing-keys/rotate", null);
        rotate.StatusCode.Should().Be(HttpStatusCode.OK);
        var active = (await rotate.Content.ReadFromJsonAsync<JsonObject>())!["keyId"].Str();

        var after = await PublishedKeyIdsAsync();
        after.Should().Contain(active).And.Contain(before, "a retired key stays published through its grace period");

        foreach (var retired in before)
        {
            (await admin.PostAsync($"/admin/signing-keys/{retired}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        (await PublishedKeyIdsAsync()).Should().Equal(active);
        (await admin.PostAsync($"/admin/signing-keys/{active}/revoke", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private HttpClient SignedClient(string profile, AgentSigner signer)
    {
        factory.Agents.ServeWithKeys(profile, signer.Jwk);
        var client = factory.CreateDefaultClient(signer);
        client.DefaultRequestHeaders.Add("UCP-Agent", $"profile=\"{factory.Agents.UrlOf(profile)}\"");
        return client;
    }

    private async Task<string> RegisterAsync(HttpClient admin, string profile)
    {
        using var response = await admin.PostAsJsonAsync("/admin/agents", new { profileUrl = factory.Agents.UrlOf(profile), name = profile });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonObject>())!["agent"]!["id"].Str();
    }

    private async Task<JsonObject> FindAgentAsync(HttpClient admin, string profile)
    {
        var agents = (await admin.GetFromJsonAsync<JsonArray>("/admin/agents"))!;
        return agents.Single(a => a!["profileUrl"].Str() == factory.Agents.UrlOf(profile))!.AsObject();
    }

    private async Task<List<string>> PublishedKeyIdsAsync()
    {
        using var client = factory.CreateClient();
        var profile = (await client.GetFromJsonAsync<JsonObject>("/.well-known/ucp"))!;
        return [.. profile["keys"]!.AsArray().Select(k => k!["kid"].Str())];
    }

    /// <summary>Checks the response signature the way an agent would: against the key the business profile publishes.</summary>
    private async Task ShouldBeSignedByTheBusinessAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsByteArrayAsync();
        var digest = string.Join(", ", response.Headers.GetValues(ContentDigest.HeaderName));
        ContentDigest.Matches(digest, body).Should().BeTrue();

        StructuredFields.TryParseDictionary(string.Join(", ", response.Headers.GetValues("Signature-Input")), out var inputs).Should().BeTrue();
        StructuredFields.TryParseDictionary(string.Join(", ", response.Headers.GetValues("Signature")), out var signatures).Should().BeTrue();
        var input = inputs["sig1"];

        // Security review M6: the signature also covers the echoed Request-Id, which ties the response to its request.
        ((IEnumerable<SfItem>)input.Value).Select(c => (string)c.Value).Should().Equal("@status", "content-digest", "content-type", "request-id");
        var view = new HttpMessageView
        {
            Status = (int)response.StatusCode,
            Headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                [ContentDigest.HeaderName] = [digest],
                ["Content-Type"] = [response.Content.Headers.ContentType!.ToString()],
                ["Request-Id"] = [.. response.Headers.GetValues("Request-Id")],
            },
            Body = body,
        };
        SignatureBase.TryBuild(view, input, out var signatureBase, out var failure).Should().BeTrue(failure);

        using var client = factory.CreateClient();
        var profile = (await client.GetFromJsonAsync<JsonObject>("/.well-known/ucp"))!;
        var jwk = profile["keys"]!.AsArray().Single(k => k!["kid"].Str() == input.TextParameter("keyid"))!;
        using var key = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = Base64Url.DecodeFromChars(jwk["x"].Str()), Y = Base64Url.DecodeFromChars(jwk["y"].Str()) },
        });
        key.VerifyData(Encoding.ASCII.GetBytes(signatureBase), (byte[])signatures["sig1"].Value, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
            .Should().BeTrue();

        // The same signed response shown as the answer to another request does not verify.
        var elsewhere = new HttpMessageView
        {
            Status = view.Status,
            Headers = new Dictionary<string, IReadOnlyList<string>>(view.Headers, StringComparer.OrdinalIgnoreCase) { ["Request-Id"] = ["another-request"] },
            Body = body,
        };
        SignatureBase.TryBuild(elsewhere, input, out var otherBase, out _).Should().BeTrue();
        key.VerifyData(Encoding.ASCII.GetBytes(otherBase), (byte[])signatures["sig1"].Value, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
            .Should().BeFalse();
    }
}
