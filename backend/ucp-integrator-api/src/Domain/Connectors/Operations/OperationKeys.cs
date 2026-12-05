namespace UcpIntegrator.Domain.Connectors.Operations;

public static class OperationKeys
{
    public const string CatalogSearch = "catalog.search";
    public const string CatalogLookup = "catalog.lookup";
    public const string CartCreate = "cart.create";
    public const string CartGet = "cart.get";
    public const string CartSetLines = "cart.setLines";
    public const string CartSetBuyer = "cart.setBuyer";
    public const string CartSetShippingAddress = "cart.setShippingAddress";
    public const string CartSelectFulfillmentOption = "cart.selectFulfillmentOption";
    public const string CartApplyDiscountCodes = "cart.applyDiscountCodes";
    public const string FulfillmentGetOptions = "fulfillment.getOptions";
    public const string OrderPlacePending = "order.placePending";
    public const string OrderGet = "order.get";
    public const string OrderListForCustomer = "order.listForCustomer";
    public const string OrderCancel = "order.cancel";
    public const string PaymentPay = "payment.pay";
    public const string PaymentPayWithSavedToken = "payment.payWithSavedToken";
    public const string CustomerFindByPhone = "customer.findByPhone";
    public const string CustomerGetAddresses = "customer.getAddresses";
    public const string CustomerListSavedPaymentTokens = "customer.listSavedPaymentTokens";
    public const string OrderEventsPollChangedSince = "orderEvents.pollChangedSince";
}
