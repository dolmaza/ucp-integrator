using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Orders.Commands.IngestPlatformWebhook;

namespace UcpIntegrator.Api.Endpoints.Webhooks;

/// <summary>
/// Where the e-commerce platform reports order changes (PLAN §3.8). Anonymous by necessity, as the platform holds no
/// admin token: every call is authenticated by the HMAC signature over its body instead, and only says which orders to
/// read back from the platform.
/// </summary>
internal sealed class PlatformWebhookEndpoints : IEndpointGroup
{
    public const string Path = "/platform/webhooks/orders";
    private const int MaxBodyBytes = 256 * 1024;

    public void Map(IEndpointRouteBuilder app) =>
        app.MapPost(Path, async (HttpContext http, ICommandHandler<IngestPlatformWebhookCommand> handler, CancellationToken ct) =>
            {
                if (http.Request.ContentLength > MaxBodyBytes)
                {
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                }

                if (await ReadBoundedAsync(http.Request.Body, ct) is not { } body)
                {
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                }

                var headers = http.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);
                var ingested = await handler.HandleAsync(new IngestPlatformWebhookCommand(body, headers), ct);
                return ingested.IsSuccess ? Results.Accepted() : ResultHttpExtensions.ToProblem(ingested.Error);
            })
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.PlatformWebhook)
            .WithTags("Platform")
            .WithName("IngestPlatformOrderWebhook")
            .WithSummary("The platform's order webhook: HMAC-signed with its timestamp; the orders it names are read back from the platform by the Worker.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

    /// <summary>
    /// Reads the body, or null when it is larger than allowed. A chunked body declares no length, so reading stops one
    /// byte past the limit: an anonymous caller cannot make the gateway buffer more than that before it is verified.
    /// </summary>
    internal static async Task<byte[]?> ReadBoundedAsync(Stream body, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxBodyBytes + 1];
        var length = 0;
        int read;
        while (length < buffer.Length && (read = await body.ReadAsync(buffer.AsMemory(length), cancellationToken)) > 0)
        {
            length += read;
        }

        return length > MaxBodyBytes ? null : buffer[..length];
    }
}
