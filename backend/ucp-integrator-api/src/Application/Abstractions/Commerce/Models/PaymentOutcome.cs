namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

public sealed record PaymentOutcome(
    PaymentOutcomeStatus Status,
    string? RedirectUrl = null,
    string? PaymentRef = null,
    string? FailureReason = null);
