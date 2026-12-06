namespace UcpIntegrator.Api.Authorization;

public sealed class AuthRateLimitOptions
{
    public const string SectionName = "RateLimiting:Auth";

    public int PermitLimit { get; init; } = 10;

    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Requests a minute from one IP to the OAuth endpoints and hosted sign-in pages.</summary>
    public int OAuthPermitLimit { get; init; } = 60;

    /// <summary>
    /// Requests a minute from one IP (one /64 for IPv6) to the UCP service. An agent platform sends all its shoppers'
    /// calls from few addresses, so this sits well above the default per-agent limit; raise it with that one.
    /// </summary>
    public int UcpPermitLimit { get; init; } = 600;
}
