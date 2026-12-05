using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.Checkout;

public interface ICheckoutSessionRepository
{
    Task<CheckoutSession?> GetAsync(CheckoutSessionId id, CancellationToken cancellationToken);

    /// <summary>The checkout still open for a cart, which conversion returns instead of opening a second one.</summary>
    Task<CheckoutSession?> FindOpenForCartAsync(CartSessionId cartId, CancellationToken cancellationToken);

    /// <summary>What sessions completed for a linked identity through <paramref name="path"/> since <paramref name="since"/> charged, in minor units.</summary>
    Task<long> SumChargedAsync(string linkedIdentityId, PaymentPath path, DateTimeOffset since, CancellationToken cancellationToken);

    void Add(CheckoutSession session);
}
