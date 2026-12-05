namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <summary>The <c>ucp</c> member every response carries: the version that processed it and what was active.</summary>
public sealed record UcpResponseMetadata
{
    public required string Version { get; init; }

    public string Status { get; init; } = "success";

    public IReadOnlyDictionary<string, IReadOnlyList<CapabilityVersion>>? Capabilities { get; init; }

    public IReadOnlyDictionary<string, IReadOnlyList<object>>? PaymentHandlers { get; init; }
}
