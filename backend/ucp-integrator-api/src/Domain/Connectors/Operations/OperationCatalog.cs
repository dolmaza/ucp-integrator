namespace UcpIntegrator.Domain.Connectors.Operations;

/// <summary>
/// The canonical contract every connector implements. The order is the order a full test run executes in:
/// each step can use what earlier steps returned (a cart before its lines, an order before its payment).
/// </summary>
public static class OperationCatalog
{
    public static IReadOnlyList<OperationDescriptor> All { get; } =
    [
        new(OperationKeys.CatalogSearch, CommercePort.Catalog, Required: true, ChangesPlatformState: false),
        new(OperationKeys.CatalogLookup, CommercePort.Catalog, Required: true, ChangesPlatformState: false),
        new(OperationKeys.CartCreate, CommercePort.Cart, Required: true, ChangesPlatformState: true),
        new(OperationKeys.CartSetLines, CommercePort.Cart, Required: true, ChangesPlatformState: true),
        new(OperationKeys.CartSetBuyer, CommercePort.Cart, Required: true, ChangesPlatformState: true),
        new(OperationKeys.CartSetShippingAddress, CommercePort.Cart, Required: true, ChangesPlatformState: true),
        new(OperationKeys.FulfillmentGetOptions, CommercePort.Fulfillment, Required: false, ChangesPlatformState: false),
        new(OperationKeys.CartSelectFulfillmentOption, CommercePort.Cart, Required: true, ChangesPlatformState: true),
        new(OperationKeys.CartApplyDiscountCodes, CommercePort.Cart, Required: true, ChangesPlatformState: true),
        new(OperationKeys.CartGet, CommercePort.Cart, Required: true, ChangesPlatformState: false),
        new(OperationKeys.OrderPlacePending, CommercePort.Order, Required: true, ChangesPlatformState: true),
        new(OperationKeys.PaymentPay, CommercePort.Payment, Required: true, ChangesPlatformState: true),
        new(OperationKeys.CustomerFindByPhone, CommercePort.Customer, Required: false, ChangesPlatformState: false),
        new(OperationKeys.CustomerGetAddresses, CommercePort.Customer, Required: false, ChangesPlatformState: false),
        new(OperationKeys.CustomerListSavedPaymentTokens, CommercePort.Customer, Required: false, ChangesPlatformState: false),
        new(OperationKeys.PaymentPayWithSavedToken, CommercePort.Payment, Required: false, ChangesPlatformState: true),
        new(OperationKeys.OrderGet, CommercePort.Order, Required: true, ChangesPlatformState: false),
        new(OperationKeys.OrderListForCustomer, CommercePort.Order, Required: true, ChangesPlatformState: false),
        new(OperationKeys.OrderEventsPollChangedSince, CommercePort.OrderEvents, Required: false, ChangesPlatformState: false),
        new(OperationKeys.OrderCancel, CommercePort.Order, Required: true, ChangesPlatformState: true),
    ];

    private static readonly Dictionary<string, OperationDescriptor> ByKey = All.ToDictionary(o => o.Key, StringComparer.Ordinal);

    public static OperationDescriptor? Find(string key) => ByKey.GetValueOrDefault(key);

    public static bool IsKnown(string key) => ByKey.ContainsKey(key);
}
