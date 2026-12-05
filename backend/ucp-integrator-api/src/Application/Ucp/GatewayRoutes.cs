namespace UcpIntegrator.Application.Ucp;

/// <summary>Public pages of the gateway that its own links point at.</summary>
public static class GatewayRoutes
{
    /// <summary>The buyer's way back from a platform payment page; public, as a browser follows it.</summary>
    public const string PaymentReturnPath = "/payments/return";
}
