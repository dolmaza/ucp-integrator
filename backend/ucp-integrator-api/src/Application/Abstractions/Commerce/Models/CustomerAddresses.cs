namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record CustomerAddresses(IReadOnlyList<CanonicalAddress> Addresses);
