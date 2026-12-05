namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>The payment paths of ADR-0005; a connector advertises only the ones its operations can carry.</summary>
public enum PaymentPath
{
    HostedPage,
    WalletToken,
    CashOnDelivery,
    SavedToken,
}
