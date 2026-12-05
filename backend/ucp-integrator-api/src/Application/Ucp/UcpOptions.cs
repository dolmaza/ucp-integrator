namespace UcpIntegrator.Application.Ucp;

public sealed class UcpOptions
{
    public const string SectionName = "Ucp";

    /// <summary>
    /// The public origin agents reach this gateway at, e.g. <c>https://agents.shop.ge</c>; the profile advertises
    /// <c>{PublicBaseUrl}/ucp/v1</c>. Required outside development, where the request's own origin is used.
    /// </summary>
    public string? PublicBaseUrl { get; init; }

    public TimeSpan CheckoutLifetime { get; init; } = TimeSpan.FromHours(6);

    public TimeSpan CartLifetime { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Catalog reads are cached briefly; carts never are (ADR-0003).</summary>
    public TimeSpan CatalogCacheTtl { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan ProfileCacheTtl { get; init; } = TimeSpan.FromMinutes(5);

    public TimeSpan ProfileCacheMaxTtl { get; init; } = TimeSpan.FromHours(24);

    /// <summary>The spec asks for at least 24 hours and recommends 48 (signatures.md, Replay Protection).</summary>
    public TimeSpan IdempotencyRetention { get; init; } = TimeSpan.FromHours(48);

    /// <summary>
    /// Accept <c>http</c> and private-network agent profile URLs. On only in development and conformance runs,
    /// where the test agent serves its profile from localhost.
    /// </summary>
    public bool AllowInsecureProfileUrls { get; init; }

    public int MaxDiscountCodes { get; init; } = 10;

    public int MaxLineItems { get; init; } = 100;

    public int MaxLookupIds { get; init; } = 50;
}
