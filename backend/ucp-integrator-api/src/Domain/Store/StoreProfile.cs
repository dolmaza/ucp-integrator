namespace UcpIntegrator.Domain.Store;

/// <summary>How the store presents itself to agents: its name, currency and the pages it links to.</summary>
public sealed record StoreProfile(
    string Name,
    string Currency,
    string? StorefrontUrl = null,
    string? TermsUrl = null,
    string? PrivacyUrl = null)
{
    public const int MaxNameLength = 100;

    public const int MaxUrlLength = 2048;

    public static readonly StoreProfile Default = new("Store", "GEL");
}
