using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Store;

/// <summary>The settings in force for this request: the saved ones, or the defaults before an admin saved any.</summary>
internal sealed class StoreSettingsProvider(IStoreSettingsRepository repository)
{
    private StoreSettings? _current;

    public async Task<StoreSettings> CurrentAsync(CancellationToken cancellationToken) =>
        _current ??= await repository.GetAsync(cancellationToken) ?? StoreSettings.Defaults();
}
