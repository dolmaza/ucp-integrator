namespace UcpIntegrator.Application.Abstractions.Commerce.Models;

/// <param name="Token">The wallet token, for <see cref="PaymentInstrumentType.WalletToken"/>.</param>
/// <param name="Provider">The wallet that issued the token, e.g. <c>google_pay</c>.</param>
public sealed record PaymentInstrument(PaymentInstrumentType Type, string? Token = null, string? Provider = null);
