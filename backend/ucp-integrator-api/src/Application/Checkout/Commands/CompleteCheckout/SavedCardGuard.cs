using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Ucp;
using UcpIntegrator.Application.Ucp.Models.Common;
using UcpIntegrator.Application.Ucp.Negotiation;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;
using UcpIntegrator.Domain.Payments;

namespace UcpIntegrator.Application.Checkout.Commands.CompleteCheckout;

/// <summary>
/// The merchant's guardrails on charging a saved card with no buyer present (ADR-0006), on top of the mandate's own
/// constraints: a linked buyer, a card that buyer saved, and the store's per-order, per-day and category limits.
/// </summary>
internal sealed class SavedCardGuard(ILinkedIdentityResolver identities, ICheckoutSessionRepository sessions, TimeProvider clock)
{
    /// <returns>The linked buyer, or the message that refuses the payment.</returns>
    public async Task<Result<(LinkedIdentity? Buyer, UcpMessage? Refusal)>> CheckAsync(
        UcpSession ucp, CheckoutState state, string cardRef, PaymentSettings settings, CancellationToken cancellationToken)
    {
        var buyer = await identities.ResolveAsync(ucp, cancellationToken);
        if (buyer is null || ucp.Ports.Customer is not { } customers)
        {
            return Refuse(CompletionRefusals.IdentityRequired());
        }

        var cards = await customers.ListSavedPaymentTokensAsync(new CustomerRefInput(buyer.CustomerRef), cancellationToken);
        if (cards.IsFailure)
        {
            return UcpErrors.ServiceUnavailable;
        }

        if (!cards.Value.Tokens.Any(t => string.Equals(t.Ref, cardRef, StringComparison.Ordinal)))
        {
            return Refuse(CompletionRefusals.Instrument("The buyer has no saved card with that id."));
        }

        var amount = state.Cart.Total.AmountMinor;
        if (amount > settings.SavedCardMaxPerOrderMinor)
        {
            return Refuse(CompletionRefusals.Limit("This order is above what the store lets a saved card pay without the buyer."));
        }

        if (await OverDailyLimitAsync(buyer, state.Session.Id, amount, settings, cancellationToken))
        {
            return Refuse(DailyLimit);
        }

        if (settings.SavedCardCategories.Length > 0)
        {
            var ids = state.Cart.Lines.Select(l => l.ProductId).Distinct(StringComparer.Ordinal).ToList();
            var products = await ucp.Ports.Catalog.LookupAsync(new CatalogLookupInput(ids), cancellationToken);
            if (products.IsFailure)
            {
                return UcpErrors.ServiceUnavailable;
            }

            var categories = ids.Select(id => products.Value.Items.FirstOrDefault(p => p.Id == id)?.Category);
            if (!settings.AllowsCategories(categories))
            {
                return Refuse(CompletionRefusals.Limit("The store does not let a saved card pay for some of these items without the buyer."));
            }
        }

        return (buyer, (UcpMessage?)null);
    }

    /// <summary>
    /// Checks the daily limit again once this session has reserved its charge (and saved it). A completion for the same
    /// buyer running at the same moment has then either reserved its own charge, which this sum counts, or not yet
    /// checked, and its check will count this one: the limit can refuse both, but never pass both over it.
    /// </summary>
    public async Task<UcpMessage?> ConfirmReservationAsync(
        LinkedIdentity buyer, CheckoutSessionId session, long amountMinor, PaymentSettings settings, CancellationToken cancellationToken) =>
        await OverDailyLimitAsync(buyer, session, amountMinor, settings, cancellationToken) ? DailyLimit : null;

    private static readonly UcpMessage DailyLimit =
        CompletionRefusals.Limit("This order would take the buyer's saved-card payments today above the store's daily limit.");

    private async Task<bool> OverDailyLimitAsync(
        LinkedIdentity buyer, CheckoutSessionId session, long amountMinor, PaymentSettings settings, CancellationToken cancellationToken)
    {
        // Per store customer, whichever link or agent the charge came through (security review M3).
        var spent = await sessions.SumChargedAsync(buyer.CustomerRef, PaymentPath.SavedToken, clock.GetUtcNow().AddDays(-1), session, cancellationToken);
        return spent + amountMinor > settings.SavedCardMaxPerDayMinor;
    }

    private static Result<(LinkedIdentity? Buyer, UcpMessage? Refusal)> Refuse(UcpMessage message) => (null, message);
}
