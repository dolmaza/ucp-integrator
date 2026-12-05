using UcpIntegrator.Application.Ucp.Models.Common;

namespace UcpIntegrator.Application.Ucp.Models.Checkout;

/// <summary>A shipping destination as an agent sends it: a postal address with the id the agent chose for it.</summary>
public sealed record ShippingDestinationRequest : UcpPostalAddress
{
    public string? Id { get; init; }
}
