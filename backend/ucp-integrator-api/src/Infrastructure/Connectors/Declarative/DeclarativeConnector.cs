using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Connectors;
using UcpIntegrator.Application.Abstractions.Monitoring;
using UcpIntegrator.Application.Connectors.Canonical;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Connectors.Operations;
using UcpIntegrator.Infrastructure.Connectors.Declarative.Mapping;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative;

/// <summary>The canonical ports, carried out by a connector definition's declarative operations.</summary>
internal sealed class DeclarativeConnector(ConnectorDefinition definition, IOperationExecutor executor, IUpstreamCallRecorder? upstream = null)
    : ICatalogPort, ICartPort, IFulfillmentPort, IOrderPort, IPaymentPort, ICustomerPort, IOrderEventSource
{
    public Task<Result<CatalogPage>> SearchAsync(CatalogSearchInput input, CancellationToken cancellationToken) =>
        RunAsync<CatalogSearchInput, CatalogPage>(OperationKeys.CatalogSearch, input, cancellationToken);

    public Task<Result<CatalogLookupResult>> LookupAsync(CatalogLookupInput input, CancellationToken cancellationToken) =>
        RunAsync<CatalogLookupInput, CatalogLookupResult>(OperationKeys.CatalogLookup, input, cancellationToken);

    public Task<Result<CanonicalCart>> CreateAsync(CreateCartInput input, CancellationToken cancellationToken) =>
        RunAsync<CreateCartInput, CanonicalCart>(OperationKeys.CartCreate, input, cancellationToken);

    public Task<Result<CanonicalCart>> GetAsync(CartRefInput input, CancellationToken cancellationToken) =>
        RunAsync<CartRefInput, CanonicalCart>(OperationKeys.CartGet, input, cancellationToken);

    public Task<Result<CanonicalCart>> SetLinesAsync(SetCartLinesInput input, CancellationToken cancellationToken) =>
        RunAsync<SetCartLinesInput, CanonicalCart>(OperationKeys.CartSetLines, input, cancellationToken);

    public Task<Result<CanonicalCart>> SetBuyerAsync(SetCartBuyerInput input, CancellationToken cancellationToken) =>
        RunAsync<SetCartBuyerInput, CanonicalCart>(OperationKeys.CartSetBuyer, input, cancellationToken);

    public Task<Result<CanonicalCart>> SetShippingAddressAsync(SetShippingAddressInput input, CancellationToken cancellationToken) =>
        RunAsync<SetShippingAddressInput, CanonicalCart>(OperationKeys.CartSetShippingAddress, input, cancellationToken);

    public Task<Result<CanonicalCart>> SelectFulfillmentOptionAsync(SelectFulfillmentOptionInput input, CancellationToken cancellationToken) =>
        RunAsync<SelectFulfillmentOptionInput, CanonicalCart>(OperationKeys.CartSelectFulfillmentOption, input, cancellationToken);

    public Task<Result<CanonicalCart>> ApplyDiscountCodesAsync(ApplyDiscountCodesInput input, CancellationToken cancellationToken) =>
        RunAsync<ApplyDiscountCodesInput, CanonicalCart>(OperationKeys.CartApplyDiscountCodes, input, cancellationToken);

    public Task<Result<FulfillmentOptions>> GetOptionsAsync(CartRefInput input, CancellationToken cancellationToken) =>
        RunAsync<CartRefInput, FulfillmentOptions>(OperationKeys.FulfillmentGetOptions, input, cancellationToken);

    public Task<Result<CanonicalOrder>> PlacePendingAsync(PlacePendingOrderInput input, CancellationToken cancellationToken) =>
        RunAsync<PlacePendingOrderInput, CanonicalOrder>(OperationKeys.OrderPlacePending, input, cancellationToken);

    public Task<Result<CanonicalOrder>> GetAsync(OrderRefInput input, CancellationToken cancellationToken) =>
        RunAsync<OrderRefInput, CanonicalOrder>(OperationKeys.OrderGet, input, cancellationToken);

    public Task<Result<OrderPage>> ListForCustomerAsync(ListCustomerOrdersInput input, CancellationToken cancellationToken) =>
        RunAsync<ListCustomerOrdersInput, OrderPage>(OperationKeys.OrderListForCustomer, input, cancellationToken);

    public Task<Result<CanonicalOrder>> CancelAsync(OrderRefInput input, CancellationToken cancellationToken) =>
        RunAsync<OrderRefInput, CanonicalOrder>(OperationKeys.OrderCancel, input, cancellationToken);

    public Task<Result<PaymentOutcome>> PayAsync(PayInput input, CancellationToken cancellationToken) =>
        RunAsync<PayInput, PaymentOutcome>(OperationKeys.PaymentPay, input, cancellationToken);

    public Task<Result<PaymentOutcome>> PayWithSavedTokenAsync(PayWithSavedTokenInput input, CancellationToken cancellationToken) =>
        RunAsync<PayWithSavedTokenInput, PaymentOutcome>(OperationKeys.PaymentPayWithSavedToken, input, cancellationToken);

    public async Task<Result<CanonicalCustomer?>> FindByPhoneAsync(FindCustomerByPhoneInput input, CancellationToken cancellationToken)
    {
        var found = await RunAsync<FindCustomerByPhoneInput, CanonicalCustomer>(OperationKeys.CustomerFindByPhone, input, cancellationToken);
        return found.IsSuccess ? found.Value
            : found.Error.Code == PlatformErrors.CodeFor(CanonicalErrorCode.NotFound) ? Result.Success<CanonicalCustomer?>(null)
            : Result.Failure<CanonicalCustomer?>(found.Error);
    }

    public Task<Result<CustomerAddresses>> GetAddressesAsync(CustomerRefInput input, CancellationToken cancellationToken) =>
        RunAsync<CustomerRefInput, CustomerAddresses>(OperationKeys.CustomerGetAddresses, input, cancellationToken);

    public Task<Result<SavedPaymentTokens>> ListSavedPaymentTokensAsync(CustomerRefInput input, CancellationToken cancellationToken) =>
        RunAsync<CustomerRefInput, SavedPaymentTokens>(OperationKeys.CustomerListSavedPaymentTokens, input, cancellationToken);

    public Task<Result<OrderChangesPage>> PollChangedSinceAsync(PollOrderChangesInput input, CancellationToken cancellationToken) =>
        RunAsync<PollOrderChangesInput, OrderChangesPage>(OperationKeys.OrderEventsPollChangedSince, input, cancellationToken);

    private async Task<Result<TOutput>> RunAsync<TInput, TOutput>(string operationKey, TInput input, CancellationToken cancellationToken)
    {
        if (!definition.Operations.ContainsKey(operationKey))
        {
            return PlatformErrors.NotSupported(operationKey);
        }

        var execution = await executor.ExecuteAsync(definition, operationKey, (JsonObject)CanonicalJson.ToNode(input)!, cancellationToken);
        if (execution.Failure is { } failure)
        {
            upstream?.Record(operationKey, Outcome(failure.Stage), execution.Duration);
            return PlatformErrors.From(failure);
        }

        var bound = CanonicalJson.Bind<TOutput>(execution.Output);
        upstream?.Record(operationKey, bound.IsSuccess ? UpstreamCallOutcome.Success : UpstreamCallOutcome.MappingError, execution.Duration);
        return bound.IsSuccess ? bound : PlatformErrors.ContractViolation(operationKey, bound.Error.Message);
    }

    private static UpstreamCallOutcome Outcome(FailureStage stage) => stage switch
    {
        FailureStage.Platform => UpstreamCallOutcome.PlatformError,
        FailureStage.Transport => UpstreamCallOutcome.TransportError,
        _ => UpstreamCallOutcome.MappingError,
    };
}
