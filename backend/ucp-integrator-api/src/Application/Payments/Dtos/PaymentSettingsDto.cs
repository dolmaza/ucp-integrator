using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Application.Payments.Dtos;

/// <param name="Path">The payment path (ADR-0005).</param>
/// <param name="Enabled">The Admin switched it on.</param>
/// <param name="SupportedByConnector">The published connector can carry it.</param>
/// <param name="Advertised">Agents see it now: switched on, carried, and (for a wallet or a saved card) fully set up.</param>
/// <param name="HandlerName">The handler agents see it as, once advertised.</param>
/// <param name="RequiresMandate">Orders paid this way complete only with an AP2 checkout mandate. Always true for a saved card.</param>
public sealed record PaymentPathDto(
    PaymentPath Path, bool Enabled, bool SupportedByConnector, bool Advertised, string? HandlerName, string? HandlerId, bool RequiresMandate);

public sealed record WalletHandlerDto(string Name, string Version, string SpecUrl, string SchemaUrl, string ConfigJson)
{
    public static WalletHandlerDto? From(WalletHandler? wallet) =>
        wallet is null ? null : new(wallet.Name, wallet.Version, wallet.SpecUrl, wallet.SchemaUrl, wallet.ConfigJson);
}

public sealed record SavedCardPolicyDto(
    bool Enabled, long MaxPerOrderMinor, long MaxPerDayMinor, IReadOnlyList<string> Categories, DateTimeOffset? LiabilityAcceptedAt,
    Guid? LiabilityAcceptedBy);

/// <param name="Revision">0 until first saved.</param>
/// <param name="Currency">The store's currency, the unit of the saved-card limits.</param>
public sealed record PaymentSettingsDto(
    IReadOnlyList<PaymentPathDto> Paths, WalletHandlerDto? Wallet, SavedCardPolicyDto SavedCard, string Currency, int Revision, DateTimeOffset? UpdatedAt);
