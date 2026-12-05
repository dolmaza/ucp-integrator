using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Checkout;

/// <summary>The steps every checkout operation shares: read the platform cart, apply the agent's input, answer.</summary>
internal sealed class CheckoutWorkflow(
    CartEditor editor,
    FulfillmentQuoter quoter,
    StoreSettingsProvider settings,
    IUnitOfWork unitOfWork,
    IOptions<UcpOptions> options,
    TimeProvider clock,
    ILogger<CheckoutWorkflow> logger)
{
    public UcpOptions Options => options.Value;

    public DateTimeOffset Now => clock.GetUtcNow();

    /// <returns>The platform cart, or <c>null</c> when the platform no longer has it.</returns>
    public async Task<Result<CanonicalCart?>> ReadCartAsync(UcpSession ucp, CheckoutSession session, CancellationToken cancellationToken)
    {
        var cart = await ucp.Ports.Cart.GetAsync(new CartRefInput(session.PlatformCartRef), cancellationToken);
        if (cart.IsSuccess)
        {
            return cart.Value;
        }

        return cart.Error.Is(CanonicalErrorCode.NotFound)
            ? Result.Success<CanonicalCart?>(null)
            : PlatformFailures.Unavailable(logger, "cart.get", cart.Error);
    }

    /// <summary>
    /// Applies a create or update body in the order its effects depend on each other: lines, buyer, discount
    /// codes, then fulfillment (whose options can depend on the subtotal and the address).
    /// </summary>
    public async Task<Result<CheckoutState>> ApplyAsync(
        UcpSession ucp, CheckoutSession session, CanonicalCart cart, CheckoutRequest request, IReadOnlyList<CartLineInput>? lines,
        List<UcpMessage> messages, CancellationToken cancellationToken)
    {
        var current = cart;
        if (lines is not null)
        {
            var lined = await editor.SetLinesAsync(ucp.Ports.Cart, current, lines, messages, cancellationToken);
            if (lined.IsFailure)
            {
                return lined.Error;
            }

            current = lined.Value;
        }

        var withBuyer = await editor.SetBuyerAsync(ucp.Ports.Cart, current, request.Buyer, ucp.Has(C.BuyerIdentity), messages, cancellationToken);
        if (withBuyer.IsFailure)
        {
            return withBuyer.Error;
        }

        current = withBuyer.Value;
        IReadOnlyList<string>? requestedCodes = null;
        if (ucp.Has(C.Discount) && request.Discounts is { Codes: { } codes })
        {
            var normalized = CartEditor.NormalizeCodes(codes, options.Value.MaxDiscountCodes);
            if (normalized.IsFailure)
            {
                return normalized.Error;
            }

            var discounted = await editor.SetDiscountCodesAsync(ucp.Ports.Cart, current, normalized.Value, messages, cancellationToken);
            if (discounted.IsFailure)
            {
                return discounted.Error;
            }

            current = discounted.Value;
            requestedCodes = normalized.Value;
        }

        var fulfilled = await ApplyFulfillmentAsync(ucp, session, current, request.Fulfillment, messages, cancellationToken);
        return fulfilled.IsFailure
            ? fulfilled.Error
            : new CheckoutState(session, fulfilled.Value.Cart, fulfilled.Value.Options, requestedCodes);
    }

    public async Task<Result<CheckoutState>> StateAsync(UcpSession ucp, CheckoutSession session, CanonicalCart cart, CancellationToken cancellationToken)
    {
        if (session.IsTerminal || !ucp.Has(C.Fulfillment))
        {
            return new CheckoutState(session, cart, []);
        }

        var quoted = await quoter.OptionsAsync(ucp.Ports, cart, cancellationToken);
        return quoted.IsFailure ? quoted.Error : new CheckoutState(session, cart, quoted.Value);
    }

    /// <summary>Assesses an open session's readiness, saves the session and renders the response.</summary>
    public async Task<Result<CheckoutResponse>> RespondAsync(
        UcpSession ucp, CheckoutState state, IReadOnlyList<UcpMessage> messages, CancellationToken cancellationToken)
    {
        var store = await settings.CurrentAsync(cancellationToken);
        List<UcpMessage> all = [.. messages];
        if (!state.Session.IsTerminal)
        {
            var (status, readiness) = CheckoutReadiness.Assess(ucp, state, store.BuyerFields);
            var assessed = state.Session.Assess(status, Now);
            if (assessed.IsFailure)
            {
                return assessed.Error;
            }

            all.AddRange(readiness);
        }

        var saved = await unitOfWork.SaveChangesAsync(CheckoutErrors.ChangedConcurrently, cancellationToken);
        return saved.IsFailure ? saved.Error : CheckoutAssembler.Build(ucp, state, store, all);
    }

    /// <summary>A refusal that carries no checkout, pointing the buyer at the storefront.</summary>
    public async Task<UcpErrorResponse> RefusalAsync(UcpSession ucp, UcpMessage message, CancellationToken cancellationToken)
    {
        var store = await settings.CurrentAsync(cancellationToken);
        return ucp.Refusal(C.Checkout, message, store.Profile.StorefrontUrl);
    }

    /// <summary>The answer for a session that can no longer change: what the platform cart still holds, or nothing.</summary>
    public async Task<Result<CheckoutResponse>> RespondTerminalAsync(
        UcpSession ucp, CheckoutSession session, IReadOnlyList<UcpMessage> messages, CancellationToken cancellationToken)
    {
        var cart = await ReadCartAsync(ucp, session, cancellationToken);
        if (cart.IsFailure)
        {
            return cart.Error;
        }

        var current = cart.Value ?? new CanonicalCart(
            session.PlatformCartRef, session.Currency, [], new Money(0, session.Currency), new Money(0, session.Currency));
        return await RespondAsync(ucp, new CheckoutState(session, current, []), messages, cancellationToken);
    }

    public static readonly UcpMessage NotFound =
        UcpMessage.Error(UcpErrorCodes.NotFound, "Checkout session not found or has expired.", UcpSeverity.Unrecoverable);

    public static UcpMessage StateRefusal(Error error) => error == CheckoutErrors.AlreadyCanceled
        ? UcpMessage.Error(UcpErrorCodes.AlreadyCanceled, "This checkout was canceled or has expired; start a new one.", UcpSeverity.Unrecoverable, CheckoutPaths.Status)
        : error == CheckoutErrors.AlreadyCompleted
            ? UcpMessage.Error(UcpErrorCodes.AlreadyCompleted, "This checkout is completed and can no longer change.", UcpSeverity.Unrecoverable, CheckoutPaths.Status)
            : UcpMessage.Error(UcpErrorCodes.InvalidState, "The order is being placed; this checkout cannot change now.", UcpSeverity.Recoverable, CheckoutPaths.Status);

    private async Task<Result<(CanonicalCart Cart, IReadOnlyList<FulfillmentOption> Options)>> ApplyFulfillmentAsync(
        UcpSession ucp, CheckoutSession session, CanonicalCart cart, FulfillmentRequest? request, List<UcpMessage> messages,
        CancellationToken cancellationToken)
    {
        if (!ucp.Has(C.Fulfillment))
        {
            return (cart, []);
        }

        var current = cart;
        var method = request?.Methods is { Count: > 0 } methods ? methods[0] : null;
        if (method?.Type is { } type)
        {
            FulfillmentMethodType? chosen = type switch
            {
                "shipping" => FulfillmentMethodType.Shipping,
                "pickup" => FulfillmentMethodType.Pickup,
                _ => null,
            };
            if (chosen is null)
            {
                return UcpErrors.InvalidRequest("`fulfillment.methods[0].type` must be `shipping` or `pickup`.");
            }

            var choice = session.ChooseFulfillmentMethod(chosen.Value, Now);
            if (choice.IsFailure)
            {
                return choice.Error;
            }
        }

        if (method is not null && session.FulfillmentMethod == FulfillmentMethodType.Shipping && method.Destinations is { Count: > 0 } destinations)
        {
            var named = session.NameShippingDestination(destinations[0].Id, Now);
            if (named.IsFailure)
            {
                return UcpErrors.InvalidRequest(named.Error.Message);
            }

            var addressed = await SetAddressAsync(ucp, current, destinations[0], messages, cancellationToken);
            if (addressed.IsFailure)
            {
                return addressed.Error;
            }

            current = addressed.Value;
        }

        var quoted = await quoter.OptionsAsync(ucp.Ports, current, cancellationToken);
        if (quoted.IsFailure)
        {
            return quoted.Error;
        }

        var selectedId = method?.Groups?.Select(g => g.SelectedOptionId).FirstOrDefault(id => id is not null)
                         ?? (session.FulfillmentMethod == FulfillmentMethodType.Pickup ? method?.SelectedDestinationId : null);
        if (selectedId is null || selectedId == current.SelectedFulfillmentOptionId)
        {
            return (current, quoted.Value);
        }

        var kind = session.FulfillmentMethod == FulfillmentMethodType.Pickup ? FulfillmentKind.Pickup : FulfillmentKind.Shipping;
        if (quoted.Value.SingleOrDefault(o => o.Id == selectedId && o.Kind == kind) is not { } option)
        {
            messages.Add(UcpMessage.Error(
                UcpErrorCodes.FulfillmentOptionUnavailable, "That fulfillment option is not offered for this checkout.", UcpSeverity.Recoverable,
                CheckoutPaths.SelectedOption));
            return (current, quoted.Value);
        }

        var selected = await quoter.SelectAsync(ucp.Ports, current, option, cancellationToken);
        if (selected.IsSuccess)
        {
            return (selected.Value, quoted.Value);
        }

        if (!PlatformFailures.IsRefusal(selected.Error))
        {
            return selected.Error;
        }

        messages.Add(UcpMessage.Error(
            UcpErrorCodes.FulfillmentOptionUnavailable, "The store did not accept that fulfillment option.", UcpSeverity.Recoverable,
            CheckoutPaths.SelectedOption));
        return (current, quoted.Value);
    }

    private async Task<Result<CanonicalCart>> SetAddressAsync(
        UcpSession ucp, CanonicalCart cart, UcpPostalAddress destination, List<UcpMessage> messages, CancellationToken cancellationToken)
    {
        var (address, missing) = AddressMapping.ToCanonical(destination, ucp.Has(C.AddressDetails));
        if (address is null)
        {
            messages.AddRange(missing.Select(field => UcpMessage.Error(
                UcpErrorCodes.Missing, $"The shipping address needs `{field}`.", UcpSeverity.Recoverable, $"{CheckoutPaths.Destination}.{field}")));
            return cart;
        }

        if (AddressMapping.Same(cart.ShippingAddress, address))
        {
            return cart;
        }

        var updated = await ucp.Ports.Cart.SetShippingAddressAsync(new SetShippingAddressInput(cart.Ref, address), cancellationToken);
        if (updated.IsSuccess)
        {
            return updated;
        }

        if (!PlatformFailures.IsRefusal(updated.Error))
        {
            return PlatformFailures.Unavailable(logger, "cart.setShippingAddress", updated.Error);
        }

        messages.Add(UcpMessage.Error(
            UcpErrorCodes.AddressUndeliverable, "The store did not accept this shipping address.", UcpSeverity.Recoverable, CheckoutPaths.Destination));
        return cart;
    }
}
