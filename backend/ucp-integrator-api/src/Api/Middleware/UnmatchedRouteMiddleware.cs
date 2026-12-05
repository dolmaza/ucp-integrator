namespace UcpIntegrator.Api.Middleware;

/// <summary>
/// Answers a request no endpoint serves before authorization sees it: 404 for an unknown path, 405 for a known path
/// with the wrong method. Without this the fallback policy (every endpoint needs an admin unless it says otherwise)
/// turns both into 401, which tells a UCP agent the wrong thing: the spec defines no <c>PUT /orders/{id}</c>, and
/// agents and the conformance suite read 404 and 405 as "not offered". No handler runs either way.
/// </summary>
internal sealed class UnmatchedRouteMiddleware(RequestDelegate next)
{
    // Routing's stand-in endpoint for a path that matched with another method (HttpMethodMatcherPolicy).
    private const string MethodNotAllowedEndpoint = "405 HTTP Method Not Supported";

    public Task InvokeAsync(HttpContext context)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return endpoint.DisplayName == MethodNotAllowedEndpoint && endpoint.RequestDelegate is { } answer
            ? answer(context)
            : next(context);
    }
}
