using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Orders;

/// <summary>
/// Authenticates an order webhook from the e-commerce platform (an HMAC of the body under a shared secret, as most
/// platforms sign) and finds which orders it is about. Nothing else in the body is trusted: the orders are read back.
/// </summary>
public interface IPlatformWebhookVerifier
{
    /// <returns>The platform order references, or <c>PlatformWebhook.Unauthorized</c> / <c>PlatformWebhook.Disabled</c>.</returns>
    Task<Result<IReadOnlyList<string>>> VerifyAsync(
        ReadOnlyMemory<byte> body, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken);
}
