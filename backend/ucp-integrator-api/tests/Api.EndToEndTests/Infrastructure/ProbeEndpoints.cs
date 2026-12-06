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
    public const string ClientViewRoute = "/test-probe/client-view";

    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet(FallbackPolicyRoute, () => TypedResults.Ok());
        app.MapGet(DefaultPolicyRoute, () => TypedResults.Ok()).RequireAuthorization();
        // The request as the API sees it after the forwarded-headers middleware.
        app.MapGet(ClientViewRoute, (HttpContext context) => TypedResults.Ok(new
        {
            scheme = context.Request.Scheme,
            remoteIp = context.Connection.RemoteIpAddress?.ToString(),
        })).AllowAnonymous();
    }
}
