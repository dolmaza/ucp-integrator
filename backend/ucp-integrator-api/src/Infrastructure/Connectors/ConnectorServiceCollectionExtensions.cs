using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Domain.Connectors;
using UcpIntegrator.Infrastructure.Connectors.Declarative;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Auth;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Mapping;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Paths;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Requests;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Templating;
using UcpIntegrator.Infrastructure.Connectors.Persistence;
using UcpIntegrator.Infrastructure.Connectors.Templates;
using UcpIntegrator.Infrastructure.ReadServices;

namespace UcpIntegrator.Infrastructure.Connectors;

internal static class ConnectorServiceCollectionExtensions
{
    public static IServiceCollection AddConnectors(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OutboundOptions>(configuration.GetSection(OutboundOptions.SectionName));
        services.Configure<ConnectorTemplateOptions>(configuration.GetSection(ConnectorTemplateOptions.SectionName));

        services.AddSingleton<ScribanSandbox>();
        services.AddSingleton<JsonPathQuery>();
        services.AddSingleton<RequestBuilder>();
        services.AddSingleton<ResponseMapper>();
        services.AddSingleton<ErrorRuleMatcher>();
        services.AddSingleton<OAuth2TokenCache>();
        services.AddSingleton<ISampleInputRenderer, SampleInputRenderer>();
        services.AddSingleton<IDefinitionSyntaxChecker, DefinitionSyntaxChecker>();
        services.AddSingleton<IConnectorTemplates, EmbeddedConnectorTemplates>();
        services.AddScoped<RequestAuthenticator>();
        services.AddScoped<IOperationExecutor, OperationExecutor>();

        services.AddScoped<IConnectorRepository, ConnectorRepository>();
        services.AddScoped<ITestRunStore, TestRunStore>();
        services.AddScoped<IConnectorReadService, ConnectorReadService>();

        services.AddHttpClient(ConnectorHttp.ClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                AutomaticDecompression = DecompressionMethods.All,
                ConnectTimeout = TimeSpan.FromSeconds(5),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                ConnectCallback = NetworkGuard.ConnectCallback(
                    provider.GetRequiredService<IOptions<OutboundOptions>>().Value.AllowPrivateNetworks),
            })
            .RemoveAllLoggers();

        return services;
    }
}
