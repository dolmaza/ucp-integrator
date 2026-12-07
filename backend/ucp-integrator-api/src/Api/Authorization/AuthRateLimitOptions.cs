namespace UcpIntegrator.Api.Authorization;

public sealed class AuthRateLimitOptions
{
    public const string SectionName = "RateLimiting:Auth";

    public int PermitLimit { get; init; } = 10;

    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Requests a minute from one IP to the OAuth endpoints and hosted sign-in pages.</summary>
    public int OAuthPermitLimit { get; init; } = 60;

    /// <summary>
    /// Codes one IP (one /64 for IPv6) may ask to be sent in an hour, by text or email, over all its sign-ins. A
    /// mobile carrier puts many shoppers behind one address, so this is not a per-person limit.
    /// </summary>
    public int CodeSendPermitLimit { get; init; } = 30;

    /// <summary>
    /// Requests a minute from one IP (one /64 for IPv6) to the UCP service. An agent platform sends all its shoppers'
    /// calls from few addresses, so this sits well above the default per-agent limit; raise it with that one.
    /// </summary>
    public int UcpPermitLimit { get; init; } = 600;

    /// <summary>
    /// Payment return pages a minute from one network (security review L7). A shopper opens it once per payment; the
    /// allowance covers several shoppers behind one address.
    /// </summary>
    public int PaymentReturnPermitLimit { get; init; } = 30;

    /// <summary>Platform order webhooks a minute from one network (security review L3). A shop sends one per status change.</summary>
    public int PlatformWebhookPermitLimit { get; init; } = 300;
}
