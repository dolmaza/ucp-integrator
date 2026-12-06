using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Mcp;
using UcpIntegrator.Application.Ucp.Profile;

namespace UcpIntegrator.Api.Endpoints.Ucp;

/// <summary>
/// The UCP shopping service over MCP (services/shopping/mcp.openrpc.json), declared in the business profile beside
/// REST. Stateless Streamable HTTP: no session, no server-sent stream, so GET and DELETE are refused.
/// </summary>
internal sealed class McpEndpoints : IEndpointGroup
{
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapPost(BusinessProfileBuilder.McpPath, (HttpContext http, McpServer server) => server.HandleAsync(http))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Ucp)
            .ExcludeFromDescription();

        app.MapMethods(BusinessProfileBuilder.McpPath, [HttpMethods.Get, HttpMethods.Delete], (HttpContext http) =>
            {
                http.Response.Headers.Allow = HttpMethods.Post;
                return Results.StatusCode(StatusCodes.Status405MethodNotAllowed);
            })
            .AllowAnonymous()
            .ExcludeFromDescription();
    }
}
