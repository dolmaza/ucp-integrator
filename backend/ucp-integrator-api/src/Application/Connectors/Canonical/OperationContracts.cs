using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.Connectors.Canonical;

/// <summary>Binds every operation of the canonical contract to its input and output model.</summary>
public static class OperationContracts
{
    private const string Cart = "{{ results.cart_create.ref | object.to_json }}";
    private const string Order = "{{ results.order_placePending.ref | object.to_json }}";
    private const string Customer = "{{ results.customer_findByPhone.ref | object.to_json }}";
    private const string FirstProduct = "{{ results.catalog_search.items[0].id | object.to_json }}";

    private static readonly Dictionary<string, (Type Input, Type Output, string Sample)> Shapes = new(StringComparer.Ordinal)
    {
        [OperationKeys.CatalogSearch] = (typeof(CatalogSearchInput), typeof(CatalogPage), """{ "query": "", "pageSize": 5 }"""),
        [OperationKeys.CatalogLookup] = (typeof(CatalogLookupInput), typeof(CatalogLookupResult), $$"""{ "ids": [{{FirstProduct}}] }"""),
        [OperationKeys.CartCreate] = (typeof(CreateCartInput), typeof(CanonicalCart), """{ "currency": "GEL" }"""),
        [OperationKeys.CartSetLines] = (typeof(SetCartLinesInput), typeof(CanonicalCart),
            $$"""{ "cartRef": {{Cart}}, "lines": [{ "productId": {{FirstProduct}}, "quantity": 1 }] }"""),
        [OperationKeys.CartSetBuyer] = (typeof(SetCartBuyerInput), typeof(CanonicalCart),
            $$"""{ "cartRef": {{Cart}}, "buyer": { "fullName": "Nino Beridze", "email": "nino@example.ge", "phone": "+995555123456" } }"""),
        [OperationKeys.CartSetShippingAddress] = (typeof(SetShippingAddressInput), typeof(CanonicalCart),
            $$"""{ "cartRef": {{Cart}}, "address": { "fullName": "Nino Beridze", "phone": "+995555123456", "line1": "12 Rustaveli Ave", "city": "Tbilisi", "district": "Mtatsminda", "countryCode": "GE" } }"""),
        [OperationKeys.FulfillmentGetOptions] = (typeof(CartRefInput), typeof(FulfillmentOptions), $$"""{ "cartRef": {{Cart}} }"""),
        [OperationKeys.CartSelectFulfillmentOption] = (typeof(SelectFulfillmentOptionInput), typeof(CanonicalCart),
            $$"""{ "cartRef": {{Cart}}, "optionId": {{"{{ results.fulfillment_getOptions.options[0].id | object.to_json }}"}} }"""),
        [OperationKeys.CartApplyDiscountCodes] = (typeof(ApplyDiscountCodesInput), typeof(CanonicalCart),
            $$"""{ "cartRef": {{Cart}}, "codes": ["WELCOME10"] }"""),
        [OperationKeys.CartGet] = (typeof(CartRefInput), typeof(CanonicalCart), $$"""{ "cartRef": {{Cart}} }"""),
        [OperationKeys.OrderPlacePending] = (typeof(PlacePendingOrderInput), typeof(CanonicalOrder), $$"""{ "cartRef": {{Cart}} }"""),
        [OperationKeys.PaymentPay] = (typeof(PayInput), typeof(PaymentOutcome),
            $$"""{ "orderRef": {{Order}}, "instrument": { "type": "cashOnDelivery" } }"""),
        [OperationKeys.CustomerFindByPhone] = (typeof(FindCustomerByPhoneInput), typeof(CanonicalCustomer), """{ "phone": "+995555123456" }"""),
        [OperationKeys.CustomerGetAddresses] = (typeof(CustomerRefInput), typeof(CustomerAddresses), $$"""{ "customerRef": {{Customer}} }"""),
        [OperationKeys.CustomerListSavedPaymentTokens] = (typeof(CustomerRefInput), typeof(SavedPaymentTokens), $$"""{ "customerRef": {{Customer}} }"""),
        [OperationKeys.PaymentPayWithSavedToken] = (typeof(PayWithSavedTokenInput), typeof(PaymentOutcome),
            $$"""{ "orderRef": {{Order}}, "tokenRef": {{"{{ results.customer_listSavedPaymentTokens.tokens[0].ref | object.to_json }}"}} }"""),
        [OperationKeys.OrderGet] = (typeof(OrderRefInput), typeof(CanonicalOrder), $$"""{ "orderRef": {{Order}} }"""),
        [OperationKeys.OrderListForCustomer] = (typeof(ListCustomerOrdersInput), typeof(OrderPage),
            $$"""{ "customerRef": {{Customer}}, "pageSize": 5 }"""),
        [OperationKeys.OrderEventsPollChangedSince] = (typeof(PollOrderChangesInput), typeof(OrderChangesPage), "{}"),
        [OperationKeys.OrderCancel] = (typeof(OrderRefInput), typeof(CanonicalOrder), $$"""{ "orderRef": {{Order}} }"""),
    };

    public static IReadOnlyList<OperationContract> All { get; } =
    [
        .. OperationCatalog.All.Select(o => new OperationContract(o, Shapes[o.Key].Input, Shapes[o.Key].Output, Shapes[o.Key].Sample)),
    ];

    private static readonly Dictionary<string, OperationContract> ByKey = All.ToDictionary(c => c.Key, StringComparer.Ordinal);

    public static OperationContract Get(string operationKey) => ByKey[operationKey];

    public static OperationContract? Find(string operationKey) => ByKey.GetValueOrDefault(operationKey);
}
