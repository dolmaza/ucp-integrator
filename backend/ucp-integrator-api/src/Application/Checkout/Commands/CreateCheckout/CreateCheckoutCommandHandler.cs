using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Checkout;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Checkout.Commands.CreateCheckout;

/// <summary>
/// Opens a checkout on a new platform cart, or on the agent's UCP cart when <c>cart_id</c> is given (only with
/// the cart capability; an open checkout for that cart is returned instead of a second one).
/// </summary>
internal sealed class CreateCheckoutCommandHandler(
    CheckoutWorkflow workflow,
    ICheckoutSessionRepository sessions,
    ICartSessionRepository carts,
    StoreSettingsProvider settings,
    ILogger<CreateCheckoutCommandHandler> logger)
    : ICommandHandler<CreateCheckoutCommand, UcpOutcome<CheckoutResponse>>
{
    public async Task<Result<UcpOutcome<CheckoutResponse>>> HandleAsync(CreateCheckoutCommand command, CancellationToken cancellationToken)
    {
        var (ucp, request) = (command.Ucp, command.Request);
        List<UcpMessage> messages = [];

        if (request.CartId is { } cartId && ucp.Has(C.Cart))
        {
            return await FromCartAsync(command, new CartSessionId(cartId), messages, cancellationToken);
        }

        var lines = LineItemMapping.ToCanonical(request.LineItems, workflow.Options.MaxLineItems);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        if (lines.Value.Count == 0)
        {
            return UcpErrors.InvalidRequest("A checkout needs at least one line item.");
        }

        var store = await settings.CurrentAsync(cancellationToken);
        var created = await ucp.Ports.Cart.CreateAsync(new CreateCartInput(store.Profile.Currency, request.Context?.Language), cancellationToken);
        if (created.IsFailure)
        {
            return PlatformFailures.Unavailable(logger, "cart.create", created.Error);
        }

        var lined = await ucp.Ports.Cart.SetLinesAsync(new SetCartLinesInput(created.Value.Ref, lines.Value), cancellationToken);
        if (lined.IsFailure)
        {
            return PlatformFailures.IsRefusal(lined.Error)
                ? UcpOutcomes.Refuse<CheckoutResponse>(
                    await workflow.RefusalAsync(ucp, CartEditor.LineRefusal(lined.Error, UcpSeverity.Unrecoverable), cancellationToken))
                : PlatformFailures.Unavailable(logger, "cart.setLines", lined.Error);
        }

        var session = CheckoutSession.Start(lined.Value.Ref, lined.Value.Currency, ucp.AgentProfileUrl, null, workflow.Now, workflow.Options.CheckoutLifetime);
        return await OpenAsync(command, session, lined.Value, messages, cancellationToken);
    }

    private async Task<Result<UcpOutcome<CheckoutResponse>>> FromCartAsync(
        CreateCheckoutCommand command, CartSessionId cartId, List<UcpMessage> messages, CancellationToken cancellationToken)
    {
        var ucp = command.Ucp;
        var cart = await carts.GetAsync(cartId, cancellationToken);
        if (cart is null || !cart.BelongsTo(ucp.AgentProfileUrl) || !cart.IsAvailable(workflow.Now))
        {
            return UcpOutcomes.Refuse<CheckoutResponse>(await workflow.RefusalAsync(
                ucp, UcpMessage.Error(UcpErrorCodes.NotFound, "That cart does not exist or has expired.", UcpSeverity.Unrecoverable, "$.cart_id"),
                cancellationToken));
        }

        if (await sessions.FindOpenForCartAsync(cartId, cancellationToken) is { } open && !open.ExpireIfDue(workflow.Now))
        {
            var existing = await workflow.ReadCartAsync(ucp, open, cancellationToken);
            if (existing.IsFailure)
            {
                return existing.Error;
            }

            if (existing.Value is { } existingCart)
            {
                var state = await workflow.StateAsync(ucp, open, existingCart, cancellationToken);
                var answer = state.IsFailure ? Result.Failure<CheckoutResponse>(state.Error) : await workflow.RespondAsync(ucp, state.Value, messages, cancellationToken);
                return answer.IsFailure ? answer.Error : UcpOutcomes.Accept(answer.Value);
            }
        }

        var platformCart = await ucp.Ports.Cart.GetAsync(new CartRefInput(cart.PlatformCartRef), cancellationToken);
        if (platformCart.IsFailure)
        {
            return PlatformFailures.IsRefusal(platformCart.Error)
                ? UcpOutcomes.Refuse<CheckoutResponse>(await workflow.RefusalAsync(
                    ucp, UcpMessage.Error(UcpErrorCodes.NotFound, "That cart no longer exists at the store.", UcpSeverity.Unrecoverable, "$.cart_id"),
                    cancellationToken))
                : PlatformFailures.Unavailable(logger, "cart.get", platformCart.Error);
        }

        var session = CheckoutSession.Start(
            cart.PlatformCartRef, platformCart.Value.Currency, ucp.AgentProfileUrl, cart.Id, workflow.Now, workflow.Options.CheckoutLifetime);
        // The cart's contents win over overlapping fields of the checkout body (cart/index.md, Cart-to-Checkout Conversion).
        return await OpenAsync(command with { Request = command.Request with { Buyer = null, Context = null } }, session, platformCart.Value, messages, cancellationToken);
    }

    private async Task<Result<UcpOutcome<CheckoutResponse>>> OpenAsync(
        CreateCheckoutCommand command, CheckoutSession session, CanonicalCart cart, List<UcpMessage> messages, CancellationToken cancellationToken)
    {
        sessions.Add(session);
        var applied = await workflow.ApplyAsync(command.Ucp, session, cart, command.Request, lines: null, messages, cancellationToken);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        var response = await workflow.RespondAsync(command.Ucp, applied.Value, messages, cancellationToken);
        return response.IsFailure ? response.Error : UcpOutcomes.Accept(response.Value, created: true);
    }
}
