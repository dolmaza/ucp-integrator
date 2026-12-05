namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <summary>A business outcome with no resource to return (HTTP 200, <c>ucp.status: "error"</c>).</summary>
public sealed record UcpErrorResponse
{
    public required UcpResponseMetadata Ucp { get; init; }

    public required IReadOnlyList<UcpMessage> Messages { get; init; }

    public string? ContinueUrl { get; init; }
}
