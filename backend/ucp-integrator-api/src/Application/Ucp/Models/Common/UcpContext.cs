namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <summary>The request context hints this gateway reads; others are ignored.</summary>
public sealed record UcpContext
{
    public string? Language { get; init; }

    public string? Currency { get; init; }

    public string? AddressCountry { get; init; }
}
