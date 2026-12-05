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

        var spent = await sessions.SumChargedAsync(buyer.Id, PaymentPath.SavedToken, clock.GetUtcNow().AddDays(-1), cancellationToken);
        if (spent + amount > settings.SavedCardMaxPerDayMinor)
        {
            return Refuse(CompletionRefusals.Limit("This order would take the buyer's saved-card payments today above the store's daily limit."));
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

    private static Result<(LinkedIdentity? Buyer, UcpMessage? Refusal)> Refuse(UcpMessage message) => (null, message);
}
