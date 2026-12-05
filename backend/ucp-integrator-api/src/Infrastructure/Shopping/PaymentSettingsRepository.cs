using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Payments;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Shopping;

internal sealed class PaymentSettingsRepository(UcpIntegratorDbContext db) : IPaymentSettingsRepository
{
    public Task<PaymentSettings?> GetAsync(CancellationToken cancellationToken) =>
        db.PaymentSettings.OrderBy(s => s.Id).FirstOrDefaultAsync(cancellationToken);

    public void Add(PaymentSettings settings) => db.PaymentSettings.Add(settings);
}
