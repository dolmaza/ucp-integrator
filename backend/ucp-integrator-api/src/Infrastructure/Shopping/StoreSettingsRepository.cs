using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.Store;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Shopping;

internal sealed class StoreSettingsRepository(UcpIntegratorDbContext db) : IStoreSettingsRepository
{
    public Task<StoreSettings?> GetAsync(CancellationToken cancellationToken) =>
        db.StoreSettings.OrderBy(s => s.Id).FirstOrDefaultAsync(cancellationToken);

    public void Add(StoreSettings settings) => db.StoreSettings.Add(settings);
}
