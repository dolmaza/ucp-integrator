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

    /// <summary>The session that placed the platform order, if this gateway placed it.</summary>
    Task<CheckoutSession?> FindByPlatformOrderRefAsync(string platformOrderRef, CancellationToken cancellationToken);

    /// <summary>
    /// Sessions whose placed order has waited unpaid since before <paramref name="cutoff"/>: the buyer is away on the
    /// payment page, or the payment failed and nobody paid another way.
    /// </summary>
    Task<IReadOnlyList<CheckoutSession>> ListStalePendingAsync(DateTimeOffset cutoff, int limit, CancellationToken cancellationToken);

    void Add(CheckoutSession session);
}
