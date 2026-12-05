namespace UcpIntegrator.Api.Authorization;

public sealed class AuthRateLimitOptions
{
    public const string SectionName = "RateLimiting:Auth";

    public int PermitLimit { get; init; } = 10;

    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Requests a minute from one IP to the OAuth endpoints and hosted sign-in pages.</summary>
    public int OAuthPermitLimit { get; init; } = 60;
}
