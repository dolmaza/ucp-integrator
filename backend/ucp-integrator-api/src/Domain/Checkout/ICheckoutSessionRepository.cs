using UcpIntegrator.Domain.Carts;

namespace UcpIntegrator.Domain.Checkout;

public interface ICheckoutSessionRepository
{
    Task<CheckoutSession?> GetAsync(CheckoutSessionId id, CancellationToken cancellationToken);

    /// <summary>The checkout still open for a cart, which conversion returns instead of opening a second one.</summary>
    Task<CheckoutSession?> FindOpenForCartAsync(CartSessionId cartId, CancellationToken cancellationToken);

    void Add(CheckoutSession session);
}
