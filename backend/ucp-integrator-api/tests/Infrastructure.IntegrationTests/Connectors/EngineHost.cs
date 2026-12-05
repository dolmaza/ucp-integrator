using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Infrastructure.Connectors;

namespace UcpIntegrator.Infrastructure.IntegrationTests.Connectors;

/// <summary>The declarative engine wired as in the app, with an in-memory vault and adjustable outbound options.</summary>
internal sealed class EngineHost : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public EngineHost(
        bool allowPrivateNetworks = true,
        int? maxResponseBytes = null,
        string? mockShopBaseUrl = null,
        string? wooCommerceBaseUrl = null,
        Action<IServiceCollection>? configure = null)
    {
        Dictionary<string, string?> settings = new()
        {
            ["Connectors:Outbound:AllowPrivateNetworks"] = allowPrivateNetworks.ToString(CultureInfo.InvariantCulture),
            ["Connectors:Outbound:MaxResponseBytes"] = maxResponseBytes?.ToString(CultureInfo.InvariantCulture),
            ["Connectors:Templates:MockShopBaseUrl"] = mockShopBaseUrl,
            ["Connectors:Templates:WooCommerceBaseUrl"] = wooCommerceBaseUrl,
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings.Where(s => s.Value is not null)).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IKeyVault>(Vault);
        services.AddConnectors(configuration);
        configure?.Invoke(services);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        _scope = _provider.CreateScope();
    }

    public InMemoryKeyVault Vault { get; } = new();

    public T Get<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    public Task<OperationExecution> ExecuteAsync(ConnectorDefinition definition, string operationKey, JsonObject? input = null) =>
        Get<IOperationExecutor>().ExecuteAsync(definition, operationKey, input ?? [], CancellationToken.None);

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }
}
