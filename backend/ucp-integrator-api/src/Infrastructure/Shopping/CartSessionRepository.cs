using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Shopping;

internal sealed class CartSessionRepository(UcpIntegratorDbContext db) : ICartSessionRepository
{
    public Task<CartSession?> GetAsync(CartSessionId id, CancellationToken cancellationToken) =>
        db.CartSessions.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(CartSession cart) => db.CartSessions.Add(cart);
}
