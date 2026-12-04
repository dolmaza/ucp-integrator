namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record SavedPaymentTokens(IReadOnlyList<SavedPaymentToken> Tokens);
