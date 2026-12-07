using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using UcpIntegrator.Api.Endpoints;

namespace UcpIntegrator.Api.EndToEndTests.Infrastructure;

public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string BootstrapAdminEmail = "bootstrap@test.local";
    public const string BootstrapAdminPassword = "Bootstrap-Initial-1";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.1").Build();
    private readonly RedisContainer _redis = new RedisBuilder("redis:8.4-alpine").Build();

    /// <summary>Stands in for the store: replays a full test run recorded against the mock shop.</summary>
    public RecordedShop Shop { get; } = new();

    public virtual async Task InitializeAsync() => await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());

    public new virtual async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
        await _redis.DisposeAsync();
        Shop.Dispose();
    }

    /// <summary>A client whose cookie container sends the Secure refresh cookie (it requires an https base address).</summary>
    public HttpClient CreateSessionClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        builder.UseSetting("ConnectionStrings:Database", _postgres.GetConnectionString());
        builder.UseSetting("Redis:ConnectionString", _redis.GetConnectionString());
        builder.UseSetting("Jwt:SigningKeyPem", key.ExportPkcs8PrivateKeyPem());
        builder.UseSetting("Bootstrap:Admin:Email", BootstrapAdminEmail);
        builder.UseSetting("Bootstrap:Admin:Password", BootstrapAdminPassword);
        builder.UseSetting("RateLimiting:Auth:PermitLimit", "10000");
        // Every test calls from the test server's one (absent) address.
        builder.UseSetting("RateLimiting:Auth:UcpPermitLimit", "1000000");
        builder.UseSetting("RateLimiting:Auth:OAuthPermitLimit", "1000000");
        builder.UseSetting("RateLimiting:Auth:PaymentReturnPermitLimit", "1000000");
        builder.UseSetting("RateLimiting:Auth:PlatformWebhookPermitLimit", "1000000");
        builder.UseSetting("RateLimiting:Auth:CodeSendPermitLimit", "1000000");
        builder.UseSetting("Otel:Endpoint", string.Empty);
        builder.UseSetting("KeyVault:MasterKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("Connectors:Outbound:AllowPrivateNetworks", "true");
        builder.UseSetting("Connectors:Templates:MockShopBaseUrl", Shop.Url);
        builder.ConfigureTestServices(services => services.AddTransient<IEndpointGroup, ProbeEndpoints>());
        ConfigureDependencies(builder);
    }

    /// <summary>Points the API at the dependencies a derived fixture provides instead.</summary>
    protected virtual void ConfigureDependencies(IWebHostBuilder builder)
    {
    }
}
