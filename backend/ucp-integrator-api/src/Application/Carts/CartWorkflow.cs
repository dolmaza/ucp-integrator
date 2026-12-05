using UcpIntegrator.Application.Abstractions.Commerce;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Commerce.Models;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Checkout;
using UcpIntegrator.Application.Store;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Mapping;
using UcpIntegrator.Application.Ucp.Models.Cart;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.Application.Ucp.Shopping;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Connectors.Definitions;
using C = UcpIntegrator.Application.Ucp.UcpProtocol.Capabilities;

namespace UcpIntegrator.Application.Carts;

/// <summary>The steps the cart operations share. A cart is a pre-purchase basket: no fulfillment, no readiness.</summary>
internal sealed class CartWorkflow(
    CartEditor editor,
    StoreSettingsProvider settings,
    IUnitOfWork unitOfWork,
    IOptions<UcpOptions> options,
    TimeProvider clock,
    ILogger<CartWorkflow> logger)
{
    public static readonly UcpMessage NotFound =
        UcpMessage.Error(UcpErrorCodes.NotFound, "Cart not found or has expired.", UcpSeverity.Unrecoverable);

    public UcpOptions Options => options.Value;

    public DateTimeOffset Now => clock.GetUtcNow();

    public async Task<UcpErrorResponse> RefusalAsync(UcpSession ucp, UcpMessage message, CancellationToken cancellationToken)
    {
        var store = await settings.CurrentAsync(cancellationToken);
        return ucp.Refusal(C.Cart, message, store.Profile.StorefrontUrl);
    }

    /// <returns>The platform cart, or <c>null</c> when the platform no longer has it.</returns>
    public async Task<Result<CanonicalCart?>> ReadAsync(UcpSession ucp, CartSession session, CancellationToken cancellationToken)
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

    public async Task<Result<(CanonicalCart Cart, IReadOnlyList<string>? Codes)>> ApplyAsync(
        UcpSession ucp, CanonicalCart cart, CartRequest request, IReadOnlyList<CartLineInput>? lines, List<UcpMessage> messages,
        CancellationToken cancellationToken)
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
        if (!ucp.Has(C.Discount) || request.Discounts is not { Codes: { } codes })
        {
            return (current, null);
        }

        var normalized = CartEditor.NormalizeCodes(codes, options.Value.MaxDiscountCodes);
        if (normalized.IsFailure)
        {
            return normalized.Error;
        }

        var discounted = await editor.SetDiscountCodesAsync(ucp.Ports.Cart, current, normalized.Value, messages, cancellationToken);
        return discounted.IsFailure ? discounted.Error : (discounted.Value, normalized.Value);
    }

    public async Task<Result<CartResponse>> RespondAsync(
        UcpSession ucp, CartSession session, CanonicalCart cart, IReadOnlyList<string>? codes, IReadOnlyList<UcpMessage> messages,
        CancellationToken cancellationToken)
    {
        var saved = await unitOfWork.SaveChangesAsync(CartErrors.ChangedConcurrently, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        var store = await settings.CurrentAsync(cancellationToken);
        return new CartResponse
        {
            Ucp = ucp.Metadata(C.Cart),
            Id = session.Id.Value,
            LineItems = [.. cart.Lines.Select(LineItemMapping.ToUcp)],
            Buyer = BuyerMapping.ToUcp(cart.Buyer, ucp.Has(C.BuyerIdentity)),
            Currency = cart.Currency,
            Totals = TotalsMapping.ForCart(cart, withFulfillment: false),
            Messages = messages.Count > 0 ? messages : null,
            Links = CheckoutAssembler.Links(store),
            ContinueUrl = store.Profile.StorefrontUrl,
            ExpiresAt = UcpTime.Format(session.ExpiresAt),
            Discounts = ucp.Has(C.Discount)
                ? new UcpDiscounts { Codes = codes ?? [.. (cart.Discounts ?? []).Select(d => d.Code)], Applied = TotalsMapping.Applied(cart) }
                : null,
        };
    }

    /// <summary>The session the agent may still use; anything else answers <c>not_found</c>.</summary>
    public static bool IsUsable(CartSession? session, UcpSession ucp, DateTimeOffset now) =>
        session is not null && session.BelongsTo(ucp.AgentProfileUrl) && session.IsAvailable(now);
}
