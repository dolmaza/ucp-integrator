using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Carts;
using UcpIntegrator.Domain.Checkout;
using UcpIntegrator.Domain.Connectors.Definitions;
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
            .SingleOrDefaultAsync(s => s.OpenCartId == cartId, cancellationToken);

    public async Task<long> SumChargedAsync(
        string linkedIdentityId, PaymentPath path, DateTimeOffset since, CheckoutSessionId? excluding, CancellationToken cancellationToken) =>
        await db.CheckoutSessions
            .Where(s => s.LinkedIdentityId == linkedIdentityId && s.PaymentPath == path && (excluding == null || s.Id != excluding))
            .Where(s => (s.Status == CheckoutStatus.Completed && s.CompletedAt >= since)
                        || (s.Status == CheckoutStatus.CompleteInProgress && s.CompletionStartedAt >= since)
                        || s.Status == CheckoutStatus.RequiresEscalation)
            .SumAsync(s => s.ChargedAmountMinor ?? 0, cancellationToken);

    public void Add(CheckoutSession session) => db.CheckoutSessions.Add(session);
}
