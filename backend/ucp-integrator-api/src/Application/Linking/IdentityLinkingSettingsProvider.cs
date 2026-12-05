using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking;

/// <summary>The identity linking settings in force for this request: the saved ones, or the defaults (off).</summary>
public sealed class IdentityLinkingSettingsProvider(IIdentityLinkingSettingsRepository repository)
{
    private IdentityLinkingSettings? _current;

    public async Task<IdentityLinkingSettings> CurrentAsync(CancellationToken cancellationToken) =>
        _current ??= await repository.GetAsync(cancellationToken) ?? IdentityLinkingSettings.Defaults();
}
