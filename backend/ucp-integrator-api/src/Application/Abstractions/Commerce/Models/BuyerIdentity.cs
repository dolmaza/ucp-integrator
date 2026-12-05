namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record BuyerIdentity(
    string? FullName = null,
    string? Email = null,
    string? Phone = null,
    string? PersonalId = null,
    string? PassportNo = null);
