namespace UcpIntegrator.Application.Ucp.Models.Common;

/// <summary>
/// The buyer; <see cref="PersonalId"/> and <see cref="PassportNo"/> belong to the vendor extension
/// <c>com.ucpintegration.shopping.buyer_identity</c> and are only sent when it was negotiated.
/// </summary>
public sealed record UcpBuyer
{
    public string? FirstName { get; init; }

    public string? LastName { get; init; }

    public string? Email { get; init; }

    public string? PhoneNumber { get; init; }

    public string? PersonalId { get; init; }

    public string? PassportNo { get; init; }
}
