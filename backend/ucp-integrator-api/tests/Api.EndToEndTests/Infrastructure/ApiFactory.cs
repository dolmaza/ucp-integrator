using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using UcpIntegrator.Api.Endpoints;

namespace UcpIntegrator.Api.EndToEndTests.Infrastructure;

public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string BootstrapAdminEmail = "bootstrap@test.local";
    public const string BootstrapAdminPassword = "Bootstrap-Initial-1";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.1").Build();

    public async Task InitializeAsync() => await _postgres.StartAsync();

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    /// <summary>A client whose cookie container sends the Secure refresh cookie (it requires an https base address).</summary>
    public HttpClient CreateSessionClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = true });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        builder.UseSetting("ConnectionStrings:Database", _postgres.GetConnectionString());
        builder.UseSetting("Jwt:SigningKeyPem", key.ExportPkcs8PrivateKeyPem());
        builder.UseSetting("Bootstrap:Admin:Email", BootstrapAdminEmail);
        builder.UseSetting("Bootstrap:Admin:Password", BootstrapAdminPassword);
        builder.UseSetting("RateLimiting:Auth:PermitLimit", "10000");
        builder.UseSetting("Otel:Endpoint", string.Empty);
        builder.ConfigureTestServices(services => services.AddTransient<IEndpointGroup, ProbeEndpoints>());
    }
}
