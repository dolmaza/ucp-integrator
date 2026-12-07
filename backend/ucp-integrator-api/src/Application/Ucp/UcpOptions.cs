namespace UcpIntegrator.Application.Ucp;

public sealed class UcpOptions
{
    public const string SectionName = "Ucp";

    /// <summary>
    /// The public origin agents reach this gateway at, e.g. <c>https://agents.shop.ge</c>; the profile advertises
    /// <c>{PublicBaseUrl}/ucp/v1</c>. It is also the <c>@authority</c> request signatures are checked against (security review L1). Required outside development, where the request's own origin is used.
    /// </summary>
    public string? PublicBaseUrl { get; init; }

    public TimeSpan CheckoutLifetime { get; init; } = TimeSpan.FromHours(6);

    public TimeSpan CartLifetime { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Catalog reads are cached briefly; carts never are (ADR-0003).</summary>
    public TimeSpan CatalogCacheTtl { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan ProfileCacheTtl { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The least time a profile is kept, whatever its <c>Cache-Control</c> says, and the least time between two forced
    /// refreshes of one origin after an unknown <c>kid</c> (signatures.md, Key Discovery: a 60-second floor).
    /// </summary>
    public TimeSpan ProfileCacheMinTtl { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan ProfileCacheMaxTtl { get; init; } = TimeSpan.FromHours(24);

    /// <summary>
    /// How long a failed profile fetch is remembered. A profile the origin answered badly for (an error status, a
    /// document that is not a profile) is not fetched again within it; an origin that could not be reached
    /// <see cref="ProfileOriginFailureThreshold"/> times within it is not contacted again until it lapses. Zero
    /// switches the memory off.
    /// </summary>
    public TimeSpan ProfileFailureCacheTtl { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Unreachable fetches (a refused connection, a timeout) after which an origin counts as down. More than one, so
    /// that a single slow answer does not shut out every agent of a platform for a minute.
    /// </summary>
    public int ProfileOriginFailureThreshold { get; init; } = 3;

    /// <summary>Profile fetches in flight to one origin at a time; one more is refused at once rather than queued.</summary>
    public int MaxConcurrentProfileFetchesPerOrigin { get; init; } = 4;

    /// <summary>
    /// Agents one origin may enrol by calling, whatever their status; admin-registered agents do not count. An agent is
    /// its exact profile URL, so without the cap one origin could fill the approval queue, or multiply its rate limit,
    /// by varying the URL. Past it, an admin registers the agent.
    /// </summary>
    public int MaxDiscoveredAgentsPerOrigin { get; init; } = 5;

    /// <summary>The spec asks for at least 24 hours and recommends 48 (signatures.md, Replay Protection).</summary>
    /// <summary>
    /// How long after a refresh token was exchanged the same token may be sent again and get the same new tokens.
    /// A platform whose connection dropped before the answer arrived retries; without this its retry would look
    /// like a stolen token and end the shopper's link. After it, a second use is theft and revokes the link.
    /// </summary>
    public TimeSpan RefreshRetryGrace { get; init; } = TimeSpan.FromSeconds(30);

    public TimeSpan IdempotencyRetention { get; init; } = TimeSpan.FromHours(48);

    /// <summary>
    /// Accept <c>http</c> and private-network agent profile URLs. On only in development and conformance runs,
    /// where the test agent serves its profile from localhost; the host refuses to start with it outside Development.
    /// </summary>
    public bool AllowInsecureProfileUrls { get; init; }

    /// <summary>How old a signature's <c>created</c> may be. The spec leaves freshness to the verifier (RFC 9421 §3.2.1).</summary>
    public TimeSpan SignatureMaxAge { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Tolerated clock difference for <c>created</c> in the future and <c>expires</c> in the past.</summary>
    public TimeSpan SignatureClockSkew { get; init; } = TimeSpan.FromMinutes(1);

    public int MaxDiscountCodes { get; init; } = 10;

    public int MaxLineItems { get; init; } = 100;

    public int MaxLookupIds { get; init; } = 50;
}
