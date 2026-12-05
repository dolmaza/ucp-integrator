using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Shopping;

internal sealed class CheckoutSessionRepository(UcpIntegratorDbContext db) : ICheckoutSessionRepository
{
    private static readonly CheckoutStatus[] Open =
        [CheckoutStatus.Incomplete, CheckoutStatus.RequiresEscalation, CheckoutStatus.ReadyForComplete, CheckoutStatus.CompleteInProgress];

    public Task<CheckoutSession?> GetAsync(CheckoutSessionId id, CancellationToken cancellationToken) =>
        db.CheckoutSessions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<CheckoutSession?> FindOpenForCartAsync(CartSessionId cartId, CancellationToken cancellationToken) =>
        db.CheckoutSessions
            .Where(s => s.CartId == cartId && Open.Contains(s.Status))
            .OrderByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(CheckoutSession session) => db.CheckoutSessions.Add(session);
}
