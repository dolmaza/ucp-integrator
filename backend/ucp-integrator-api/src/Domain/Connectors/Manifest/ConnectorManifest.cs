using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Domain.Connectors.Manifest;

/// <summary>
/// What a connector can do, derived from its definition. The UCP profile, negotiated capabilities and payment
/// handlers are built from it, so nothing is advertised that the connector cannot carry (PLAN §3.1).
/// </summary>
public sealed record ConnectorManifest(
    IReadOnlyList<PortSupport> Ports,
    IReadOnlyList<PaymentPath> PaymentPaths,
    IReadOnlyList<PaymentPath> UnsupportedPaymentPaths,
    IReadOnlyList<string> MissingRequiredOperations)
{
    private static readonly Dictionary<PaymentPath, string[]> PathRequirements = new()
    {
        [PaymentPath.HostedPage] = [OperationKeys.PaymentPay],
        [PaymentPath.WalletToken] = [OperationKeys.PaymentPay],
        [PaymentPath.CashOnDelivery] = [OperationKeys.PaymentPay],
        [PaymentPath.SavedToken] =
        [
            OperationKeys.PaymentPayWithSavedToken,
            OperationKeys.CustomerFindByPhone,
            OperationKeys.CustomerListSavedPaymentTokens,
        ],
    };

    /// <summary>Publishable: every required operation is there and at least one payment path can be offered.</summary>
    public bool IsComplete => MissingRequiredOperations.Count == 0 && PaymentPaths.Count > 0 && UnsupportedPaymentPaths.Count == 0;

    public bool Supports(string operationKey) =>
        Ports.Any(p => p.Operations.Contains(operationKey, StringComparer.Ordinal));

    public static IReadOnlyList<string> OperationsRequiredFor(PaymentPath path) => PathRequirements[path];

    public static ConnectorManifest From(ConnectorDefinition definition)
    {
        var configured = definition.Operations.Keys.Where(OperationCatalog.IsKnown).ToHashSet(StringComparer.Ordinal);

        var ports = OperationCatalog.All
            .GroupBy(o => o.Port)
            .Select(group =>
            {
                string[] present = [.. group.Where(o => configured.Contains(o.Key)).Select(o => o.Key)];
                string[] missing = [.. group.Where(o => !configured.Contains(o.Key)).Select(o => o.Key)];
                var level = (present.Length, missing.Length) switch
                {
                    (0, _) => PortSupportLevel.None,
                    (_, 0) => PortSupportLevel.Full,
                    _ => PortSupportLevel.Partial,
                };
                return new PortSupport(group.Key, group.Any(o => o.Required), level, present, missing);
            })
            .ToList();

        var declared = definition.PaymentPaths.Distinct().ToList();
        var supported = declared.Where(p => PathRequirements[p].All(configured.Contains)).ToList();

        return new ConnectorManifest(
            ports,
            supported,
            [.. declared.Except(supported)],
            [.. OperationCatalog.All.Where(o => o.Required && !configured.Contains(o.Key)).Select(o => o.Key)]);
    }
}
