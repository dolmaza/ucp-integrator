namespace UcpIntegrator.Domain.Store;

/// <summary>Single-tenant: the deployment has at most one settings record.</summary>
public interface IStoreSettingsRepository
{
    Task<StoreSettings?> GetAsync(CancellationToken cancellationToken);

    void Add(StoreSettings settings);
}
