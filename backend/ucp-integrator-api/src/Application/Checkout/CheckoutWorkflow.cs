using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Ap2;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Linking;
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
using UcpIntegrator.Domain.Connectors.Operations;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Checkout;

/// <summary>The steps every checkout operation shares: read the platform cart, apply the agent's input, answer.</summary>
internal sealed partial class CheckoutWorkflow(
    CartEditor editor,
    FulfillmentQuoter quoter,
    ILinkedIdentityResolver identities,
    StoreSettingsProvider settings,
    IOrderSnapshotStore snapshots,
    MerchantAuthorization merchantAuthorization,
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

        var linked = await identities.ResolveAsync(ucp, cancellationToken);
        var buyer = linked?.Profile is { } profile ? Prefill(request.Buyer, profile, current.Buyer) : request.Buyer;
        var withBuyer = await editor.SetBuyerAsync(ucp.Ports.Cart, current, buyer, ucp.Has(C.BuyerIdentity), messages, cancellationToken);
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

        var fulfilled = await ApplyFulfillmentAsync(ucp, session, current, request.Fulfillment, linked, messages, cancellationToken);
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

    /// <summary>
    /// What the checkout shows now: the platform cart while there is one, the snapshot taken at order placement once
    /// the cart became an order. Null when the platform no longer holds the cart.
    /// </summary>
    public async Task<Result<CheckoutState?>> LoadAsync(UcpSession ucp, CheckoutSession session, CancellationToken cancellationToken)
    {
        if (session.HasOrder)
        {
            return await snapshots.GetAsync(session.Id, cancellationToken) is { } snapshot
                ? new CheckoutState(session, snapshot.Cart, snapshot.Options)
                : new CheckoutState(session, EmptyCart(session), []);
        }

        var cart = await ReadCartAsync(ucp, session, cancellationToken);
        if (cart.IsFailure)
        {
            return cart.Error;
        }

        if (cart.Value is null)
        {
            return Result.Success<CheckoutState?>(null);
        }

        var state = await StateAsync(ucp, session, cart.Value, cancellationToken);
        return state.IsFailure ? state.Error : state.Value;
    }

    /// <summary>
    /// While the buyer pays on the platform's page, asks the platform whether the order is paid: a GET after the
    /// hand-off, or the buyer's return from the page, then answers with the outcome (PLAN §3.3, payment callback).
    /// </summary>
    public async Task<Result> RefreshPaymentAsync(CommercePorts ports, CheckoutSession session, CancellationToken cancellationToken)
    {
        if (!session.IsAwaitingPayment)
        {
            return Result.Success();
        }

        var order = await ports.Order.GetAsync(new OrderRefInput(session.PlatformOrderRef!), cancellationToken);
        if (order.IsFailure)
        {
            // The answer can wait for the next read; the session still shows the hand-off.
            PlatformFailures.Unavailable(logger, "order.get", order.Error);
            return Result.Success();
        }

        return ApplyPaymentStatus(session, order.Value);
    }

    /// <summary>
    /// Settles a session whose order is unpaid from the order as the platform reports it. On hold means the platform
    /// accepted the order for later payment, as cash on delivery is at Complete Checkout: the order stands. A pending
    /// order leaves the session as it is.
    /// </summary>
    public Result ApplyPaymentStatus(CheckoutSession session, CanonicalOrder order) =>
        !session.HasUnsettledOrder
            ? Result.Success()
            : order.Status switch
            {
                OrderStatus.OnHold or OrderStatus.Paid or OrderStatus.Processing or OrderStatus.Shipped or OrderStatus.Completed =>
                    session.ConfirmPayment(order.Total.AmountMinor, Now),
                OrderStatus.Cancelled or OrderStatus.Failed or OrderStatus.Refunded => session.Cancel(Now),
                _ => Result.Success(),
            };

    public void Snapshot(CheckoutState state) => snapshots.Add(state.Session.Id, new OrderSnapshot(state.Cart, state.Options));

    public Task<Result> SaveAsync(CancellationToken cancellationToken) =>
        unitOfWork.SaveChangesAsync(CheckoutErrors.ChangedConcurrently, cancellationToken);

    /// <summary>Assesses an open session's readiness, saves the session and renders the response.</summary>
    public async Task<Result<CheckoutResponse>> RespondAsync(
        UcpSession ucp, CheckoutState state, IReadOnlyList<UcpMessage> messages, CancellationToken cancellationToken)
    {
        var store = await settings.CurrentAsync(cancellationToken);
        List<UcpMessage> all = [.. messages];
        if (state.Session.IsAssessable)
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
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        if (!state.Session.HasOrder && ucp.Has(C.Fulfillment) && state.Session.FulfillmentMethod != FulfillmentMethodType.Pickup
            && await identities.ResolveAsync(ucp, cancellationToken) is { } linked)
        {
            state = state with { SavedAddresses = await SavedAddressesAsync(ucp, linked, cancellationToken) };
        }

        var response = CheckoutAssembler.Build(ucp, state, store, all);
        if (!ucp.Has(C.Ap2Mandate))
        {
            return response;
        }

        var authorized = await AuthorizeAsync(response, cancellationToken);
        if (authorized.Ap2 is not null && !state.Session.Ap2Negotiated)
        {
            // This answer carries the business's signature for the buyer to approve: remembered, so that completing
            // without AP2 later does not skip the approval (security review M2). An answer that went out unsigned,
            // for want of a signing key, gave the buyer nothing to approve and binds nobody.
            state.Session.NoteAp2Negotiated();
            var noted = await unitOfWork.SaveChangesAsync(CheckoutErrors.ChangedConcurrently, cancellationToken);
            if (noted.IsFailure)
            {
                return noted.Error;
            }
        }

        return authorized;
    }

    /// <summary>The checkout as the agent receives it, without <c>ap2</c>: what merchant authorization signs.</summary>
    public static JsonObject ToJson(CheckoutResponse response)
    {
        var node = (JsonObject)JsonSerializer.SerializeToNode(response with { Ap2 = null }, UcpJson.Options)!;
        node.Remove("ap2");
        return node;
    }

    /// <summary>Adds the business's signature over the checkout (ap2-mandates.md, Business Authorization).</summary>
    private async Task<CheckoutResponse> AuthorizeAsync(CheckoutResponse response, CancellationToken cancellationToken)
    {
        var signature = await merchantAuthorization.SignAsync(ToJson(response), cancellationToken);
        if (signature is null)
        {
            LogNoSigningKey(logger);
            return response;
        }

        return response with { Ap2 = new JsonObject { ["merchant_authorization"] = signature } };
    }

    /// <summary>A refusal that carries no checkout, pointing the buyer at the storefront.</summary>
    public async Task<UcpErrorResponse> RefusalAsync(UcpSession ucp, UcpMessage message, CancellationToken cancellationToken)
    {
        var store = await settings.CurrentAsync(cancellationToken);
        return ucp.Refusal(C.Checkout, message, store.Profile.StorefrontUrl);
    }

    /// <summary>
    /// The answer for a session that cannot change now: the order's snapshot once one is placed, else what the
    /// platform cart still holds, or nothing.
    /// </summary>
    public async Task<Result<CheckoutResponse>> RespondTerminalAsync(
        UcpSession ucp, CheckoutSession session, IReadOnlyList<UcpMessage> messages, CancellationToken cancellationToken)
    {
        if (session.HasOrder)
        {
            var placed = await LoadAsync(ucp, session, cancellationToken);
            return placed.IsFailure ? placed.Error : await RespondAsync(ucp, placed.Value!, messages, cancellationToken);
        }

        var cart = await ReadCartAsync(ucp, session, cancellationToken);
        if (cart.IsFailure)
        {
            return cart.Error;
        }

        return await RespondAsync(ucp, new CheckoutState(session, cart.Value ?? EmptyCart(session), []), messages, cancellationToken);
    }

    private static CanonicalCart EmptyCart(CheckoutSession session) =>
        new(session.PlatformCartRef, session.Currency, [], new Money(0, session.Currency), new Money(0, session.Currency));

    public static readonly UcpMessage NotFound =
        UcpMessage.Error(UcpErrorCodes.NotFound, "Checkout session not found or has expired.", UcpSeverity.Unrecoverable);

    public static UcpMessage StateRefusal(Error error) =>
        error == CheckoutErrors.AlreadyCanceled
            ? UcpMessage.Error(UcpErrorCodes.AlreadyCanceled, "This checkout was canceled or has expired; start a new one.", UcpSeverity.Unrecoverable, CheckoutPaths.Status)
            : error == CheckoutErrors.AlreadyCompleted
                ? UcpMessage.Error(UcpErrorCodes.AlreadyCompleted, "This checkout is completed and can no longer change.", UcpSeverity.Unrecoverable, CheckoutPaths.Status)
                : error == CheckoutErrors.OrderPlaced
                    ? UcpMessage.Error(
                        UcpErrorCodes.InvalidState, "The order is placed and waits for payment; complete or cancel this checkout.", UcpSeverity.Recoverable,
                        CheckoutPaths.Status)
                    : error == CheckoutErrors.PaymentPending
                        ? UcpMessage.Error(
                            UcpErrorCodes.PaymentPending, "The buyer was sent to the store's payment page; it must finish, or the checkout be canceled, first.",
                            UcpSeverity.RequiresBuyerReview, "$.payment")
                    : error == CheckoutErrors.NotReadyForCompletion
                        ? UcpMessage.Error(UcpErrorCodes.InvalidState, "This checkout is not ready to complete.", UcpSeverity.Recoverable, CheckoutPaths.Status)
                        : UcpMessage.Error(UcpErrorCodes.InvalidState, "The order is being placed; this checkout cannot change now.", UcpSeverity.Recoverable, CheckoutPaths.Status);

    /// <summary>The prefix of the ids saved addresses are offered under: <c>saved_</c> and a digest of the address (<see cref="SavedAddressId"/>).</summary>
    public const string SavedAddressPrefix = "saved_";

    /// <summary>
    /// The agent's buyer with what it left out taken from the linked account (identity linking, Business-populated
    /// values). Nothing the agent sent is overridden, and a cart that already has a buyer is left alone.
    /// </summary>
    private static UcpBuyer? Prefill(UcpBuyer? requested, LinkedProfile profile, BuyerIdentity? onCart)
    {
        if (requested is null && (onCart?.Email is not null || onCart?.Phone is not null || onCart?.FullName is not null))
        {
            return null;
        }

        var buyer = requested ?? new UcpBuyer();
        var (first, last) = BuyerMapping.SplitName(profile.FullName);
        var named = !string.IsNullOrWhiteSpace(buyer.FirstName) || !string.IsNullOrWhiteSpace(buyer.LastName);
        return buyer with
        {
            FirstName = named ? buyer.FirstName : first,
            LastName = named ? buyer.LastName : last,
            Email = string.IsNullOrWhiteSpace(buyer.Email) ? profile.Email : buyer.Email,
            PhoneNumber = string.IsNullOrWhiteSpace(buyer.PhoneNumber) ? profile.Phone : buyer.PhoneNumber,
        };
    }

    /// <summary>
    /// The id a saved address is offered under: <c>saved_</c> and a digest of the address itself, so it names the same
    /// address however the account's list is reordered, and no address at all once that one is changed or removed.
    /// </summary>
    public static string SavedAddressId(CanonicalAddress address)
    {
        var text = string.Join('|', address.Line1, address.Line2, address.City, address.District, address.Region, address.PostalCode,
            address.CountryCode, address.FullName, address.Phone, address.Landmark);
        return SavedAddressPrefix + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..16];
    }

    /// <summary>The linked buyer's addresses on the platform; none when the connector cannot list them or the store does not answer.</summary>
    private async Task<IReadOnlyList<CanonicalAddress>> SavedAddressesAsync(UcpSession ucp, LinkedIdentity linked, CancellationToken cancellationToken)
    {
        if (ucp.Ports.Customer is not { } customers || !ucp.Ports.Manifest.Supports(OperationKeys.CustomerGetAddresses))
        {
            return [];
        }

        var addresses = await customers.GetAddressesAsync(new CustomerRefInput(linked.CustomerRef), cancellationToken);
        if (addresses.IsFailure)
        {
            LogSavedAddressesUnavailable(logger, addresses.Error.Code);
            return [];
        }

        return [.. addresses.Value.Addresses.Take(50)];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The linked buyer's saved addresses could not be read: {Code}")]
    private static partial void LogSavedAddressesUnavailable(ILogger logger, string code);

    [LoggerMessage(Level = LogLevel.Error, Message = "AP2 is negotiated but the gateway has no active signing key; the checkout goes out unsigned")]
    private static partial void LogNoSigningKey(ILogger logger);

    private async Task<Result<(CanonicalCart Cart, IReadOnlyList<FulfillmentOption> Options)>> ApplyFulfillmentAsync(
        UcpSession ucp, CheckoutSession session, CanonicalCart cart, FulfillmentRequest? request, LinkedIdentity? linked, List<UcpMessage> messages,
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
        else if (method is not null && session.FulfillmentMethod == FulfillmentMethodType.Shipping
                 && method.SelectedDestinationId is { } destinationId && destinationId.StartsWith(SavedAddressPrefix, StringComparison.Ordinal)
                 && linked is not null)
        {
            // A saved address of the linked buyer, picked by the id it was offered under.
            var savedAddress = (await SavedAddressesAsync(ucp, linked, cancellationToken))
                .FirstOrDefault(a => string.Equals(SavedAddressId(a), destinationId, StringComparison.Ordinal));
            if (savedAddress is null)
            {
                messages.Add(UcpMessage.Error(
                    UcpErrorCodes.InvalidRequest, "That saved address is no longer on the buyer's account.", UcpSeverity.Recoverable,
                    CheckoutPaths.Method + ".selected_destination_id"));
            }
            else
            {
                var named = session.NameShippingDestination(destinationId, Now);
                if (named.IsFailure)
                {
                    return UcpErrors.InvalidRequest(named.Error.Message);
                }

                var addressed = await SetAddressAsync(ucp, current, AddressMapping.ToPostalAddress(savedAddress, withDetails: true), messages, cancellationToken);
                if (addressed.IsFailure)
                {
                    return addressed.Error;
                }

                current = addressed.Value;
            }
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
