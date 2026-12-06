extern alias MockShop;

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Api.EndToEndTests.Infrastructure;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;
using MockShopProgram = MockShop::Program;

namespace UcpIntegrator.Api.EndToEndTests.Ucp;

/// <summary>
/// The API with a published mock-shop connector whose calls reach the real mock shop in process, and agent
/// profiles served by <see cref="AgentProfiles"/>. Shopping tests send unsigned requests, so this fixture opens the
/// gateway to unsigned, auto-allowed agents, as the conformance stack does; <see cref="SecuredUcpApiFactory"/> keeps
/// the secure defaults.
/// </summary>
public class UcpApiFactory : ApiFactory
{
    private const string MockShopBaseUrl = "http://mock-shop.test";

    private readonly WebApplicationFactory<MockShopProgram> _mockShop = new();

    public AgentProfiles Agents { get; } = new();

    /// <summary>The buyer identity requests act for (identity linking is Phase 7); none unless a test links one.</summary>
    public TestLinkedIdentities LinkedIdentities { get; } = new();

    /// <summary>A client of the mock shop itself: its API (with the key) and its buyer-facing pages.</summary>
    public HttpClient CreateMockShopClient()
    {
        var client = _mockShop.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", RecordedShop.ApiKey);
        return client;
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await PublishMockShopConnectorAsync();
        if (OpenToUnsignedAgents)
        {
            using var admin = await CreateAdminClientAsync();
            (await admin.PutAsJsonAsync("/admin/security-policy", new
            {
                revision = 0,
                requireSignedRequests = false,
                newAgentStatus = "allowed",
                defaultRateLimitPerMinute = 100_000,
                dataRetentionDays = 90,
            })).EnsureSuccessStatusCode();
        }
    }

    /// <summary>Whether to admit unsigned requests from agents nobody approved.</summary>
    protected virtual bool OpenToUnsignedAgents => true;

    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _mockShop.DisposeAsync();
        Agents.Dispose();
    }

    /// <summary>A client speaking as the agent whose profile is <paramref name="profile"/>.</summary>
    public HttpClient CreateAgentClient(string profile = AgentProfiles.Full)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("UCP-Agent", $"profile=\"{Agents.UrlOf(profile)}\"");
        return client;
    }

    public async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = CreateSessionClient();
        var session = await client.LoginOrFailAsync("admin@local.dev");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return client;
    }

    protected override void ConfigureDependencies(IWebHostBuilder builder)
    {
        builder.UseSetting("Connectors:Templates:MockShopBaseUrl", MockShopBaseUrl);
        builder.UseSetting("Ucp:AllowInsecureProfileUrls", "true");
        // Every test agent's profile is served from one origin, so a slow answer to one test must not be remembered
        // against the next (PlatformProfileFetcherTests covers the memory).
        builder.UseSetting("Ucp:ProfileFailureCacheTtl", "00:00:00");
        builder.UseSetting("Ucp:MaxDiscoveredAgentsPerOrigin", "100000");
        builder.UseSetting("Ucp:PublicBaseUrl", "https://agents.shop.test");
        builder.UseSetting("PlatformWebhooks:Enabled", "true");
        builder.UseSetting("PlatformWebhooks:SignaturePrefix", "sha256=");
        builder.ConfigureTestServices(services =>
        {
            services.AddHttpClient(ConnectorHttp.ClientName).ConfigurePrimaryHttpMessageHandler(() => _mockShop.Server.CreateHandler());
            services.AddSingleton<ILinkedIdentityResolver>(LinkedIdentities);
        });
    }

    private async Task PublishMockShopConnectorAsync()
    {
        using var admin = await CreateAdminClientAsync();
        (await admin.PostAsJsonAsync("/admin/connector", new { name = "Mock shop", templateKey = "mock-shop" })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync("/admin/secrets/mock-shop-api-key", new { value = RecordedShop.ApiKey, allowedHosts = new[] { new Uri(MockShopBaseUrl).Host } })).EnsureSuccessStatusCode();

        using var run = await admin.PostAsJsonAsync("/admin/connector/versions/1/test-runs", new { });
        var result = await run.Content.ReadFromJsonAsync<JsonObject>();
        if (result?["run"]?["passed"]?.GetValue<bool>() != true)
        {
            throw new InvalidOperationException("The mock-shop connector failed its test run: " + result?.ToJsonString());
        }

        (await admin.PostAsync("/admin/connector/versions/1/publish", null)).EnsureSuccessStatusCode();
    }
}
