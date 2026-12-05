namespace UcpIntegrator.Domain.Carts;

public interface ICartSessionRepository
{
    Task<CartSession?> GetAsync(CartSessionId id, CancellationToken cancellationToken);

    void Add(CartSession cart);
}
