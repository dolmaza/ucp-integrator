namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record CanonicalCustomer(string Ref, string Phone, string? FullName = null, string? Email = null);
