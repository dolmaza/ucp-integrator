using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using UcpIntegrator.Api.Endpoints;

namespace UcpIntegrator.Api.EndToEndTests.Infrastructure;

/// <summary>Test-only endpoints standing in for future features, to exercise the authorization defaults.</summary>
internal sealed class ProbeEndpoints : IEndpointGroup
{
    public const string FallbackPolicyRoute = "/test-probe/fallback";
    public const string DefaultPolicyRoute = "/test-probe/default";

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet(FallbackPolicyRoute, () => TypedResults.Ok());
        app.MapGet(DefaultPolicyRoute, () => TypedResults.Ok()).RequireAuthorization();
    }
}
