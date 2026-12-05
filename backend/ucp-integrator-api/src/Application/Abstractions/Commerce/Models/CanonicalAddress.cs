namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <summary>A postal address; <c>District</c> and <c>Landmark</c> carry what Georgian deliveries rely on.</summary>
public sealed record CanonicalAddress(
    string Line1,
    string City,
    string CountryCode,
    string? FullName = null,
    string? Phone = null,
    string? Line2 = null,
    string? Region = null,
    string? District = null,
    string? PostalCode = null,
    string? Landmark = null);
