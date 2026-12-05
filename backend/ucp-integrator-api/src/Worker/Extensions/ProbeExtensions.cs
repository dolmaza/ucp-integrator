using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace UcpIntegrator.Worker.Extensions;

/// <summary>The Worker serves nothing but its probes (ARCHITECTURE §6.1): <c>/alive</c> for liveness, <c>/health</c> for its dependencies.</summary>
public static class ProbeExtensions
{
    public const string LivenessTag = "live";

    public static IServiceCollection AddLivenessCheck(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck("self", () => HealthCheckResult.Healthy(), tags: [LivenessTag]);
        return services;
    }

    public static WebApplication MapProbes(this WebApplication app)
    {
        app.MapHealthChecks("/alive", new HealthCheckOptions { Predicate = r => r.Tags.Contains(LivenessTag) });
        app.MapHealthChecks("/health");
        return app;
    }
}
