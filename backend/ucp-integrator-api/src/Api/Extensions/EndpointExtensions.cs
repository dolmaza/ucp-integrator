using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UcpIntegrator.Api.Endpoints;

namespace UcpIntegrator.Api.Extensions;

public static class EndpointExtensions
{
    public const string LivenessTag = "live";

    public static IServiceCollection AddEndpointGroups(this IServiceCollection services)
    {
        var groups = typeof(EndpointExtensions).Assembly.DefinedTypes
            .Where(t => t is { IsAbstract: false, IsInterface: false } && t.IsAssignableTo(typeof(IEndpointGroup)))
            .Select(t => ServiceDescriptor.Transient(typeof(IEndpointGroup), t));

        services.TryAddEnumerable(groups);
        return services;
    }

    public static WebApplication MapEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/alive", new HealthCheckOptions { Predicate = r => r.Tags.Contains(LivenessTag) })
            .AllowAnonymous();
        app.MapHealthChecks("/health")
            .AllowAnonymous();

        foreach (var group in app.Services.GetServices<IEndpointGroup>())
        {
            group.Map(app);
        }

        return app;
    }
}
