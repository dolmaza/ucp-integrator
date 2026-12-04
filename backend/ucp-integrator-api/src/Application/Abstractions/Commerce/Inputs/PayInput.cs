using UcpIntegrator.Application.Abstractions.Commerce.Models;

namespace UcpIntegrator.Application.Abstractions.Commerce.Inputs;

/// <param name="ReturnUrl">Where a hosted payment page sends the shopper back to.</param>
public sealed record PayInput(string OrderRef, PaymentInstrument Instrument, string? ReturnUrl = null);
