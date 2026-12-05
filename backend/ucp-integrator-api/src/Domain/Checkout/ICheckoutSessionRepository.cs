using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.Checkout;

public interface ICheckoutSessionRepository
{
    Task<CheckoutSession?> GetAsync(CheckoutSessionId id, CancellationToken cancellationToken);

    /// <summary>The checkout still open for a cart, which conversion returns instead of opening a second one.</summary>
    Task<CheckoutSession?> FindOpenForCartAsync(CartSessionId cartId, CancellationToken cancellationToken);

    /// <summary>
    /// What a linked identity was charged through <paramref name="path"/> since <paramref name="since"/>, in minor units:
    /// completed sessions, and charges other sessions reserved and are still taking (in progress, or awaiting the
    /// platform's confirmation). <paramref name="excluding"/> is the session asking, whose own charge the caller adds.
    /// </summary>
    Task<long> SumChargedAsync(
        string linkedIdentityId, PaymentPath path, DateTimeOffset since, CheckoutSessionId? excluding, CancellationToken cancellationToken);

    void Add(CheckoutSession session);
}
