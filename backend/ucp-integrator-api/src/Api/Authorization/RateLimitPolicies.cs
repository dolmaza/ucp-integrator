namespace UcpIntegrator.Api.Authorization;

public static class RateLimitPolicies
{
    public const string Auth = "auth";

    /// <summary>The OAuth endpoints and hosted sign-in pages: per client IP.</summary>
    public const string OAuth = "oauth";
}
