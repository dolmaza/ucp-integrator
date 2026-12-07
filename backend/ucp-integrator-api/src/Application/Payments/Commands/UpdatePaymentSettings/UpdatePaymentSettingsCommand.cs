using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Application.Payments.Commands.UpdatePaymentSettings;

/// <param name="Revision">The revision the edit was based on; 0 to save for the first time.</param>
/// <param name="Wallet">The wallet handler declaration; null keeps the saved one.</param>
/// <param name="AcceptLiability">The saving Admin accepts the saved-card liability terms.</param>
/// <param name="MandatePaths">The paths taken only under an AP2 checkout mandate; null keeps them as they are.</param>
public sealed record UpdatePaymentSettingsCommand(
    int Revision,
    bool HostedPageEnabled,
    bool CashOnDeliveryEnabled,
    bool WalletEnabled,
    WalletHandlerInput? Wallet,
    SavedCardPolicyInput SavedCard,
    bool AcceptLiability,
    IReadOnlyList<PaymentPath>? MandatePaths = null) : IAdminAction
{
    public AdminActionDescription Describe() => AdminActionDescription.Of(
            "payments.update", null, ("hostedPage", HostedPageEnabled), ("cashOnDelivery", CashOnDeliveryEnabled), ("wallet", WalletEnabled),
            ("walletHandler", Wallet?.Name), ("savedCard", SavedCard), ("acceptLiability", AcceptLiability),
            ("mandatePaths", MandatePaths?.Select(p => p.ToString()).ToArray()));
}

public sealed record WalletHandlerInput(string Name, string Version, string SpecUrl, string SchemaUrl, string? ConfigJson);

public sealed record SavedCardPolicyInput(bool Enabled, long MaxPerOrderMinor, long MaxPerDayMinor, IReadOnlyList<string>? Categories);
