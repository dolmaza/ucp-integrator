namespace UcpIntegrator.Domain.Linking;

/// <summary>Single-tenant: the deployment has at most one identity linking settings record.</summary>
public interface IIdentityLinkingSettingsRepository
{
    Task<IdentityLinkingSettings?> GetAsync(CancellationToken cancellationToken);

    void Add(IdentityLinkingSettings settings);
}
