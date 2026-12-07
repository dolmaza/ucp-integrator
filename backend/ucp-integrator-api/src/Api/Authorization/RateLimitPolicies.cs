namespace UcpIntegrator.Api.Authorization;

public static class RateLimitPolicies
{
    public const string Auth = "auth";

    /// <summary>Asking for a sign-in code to be texted or emailed: per client network, by the hour.</summary>
    public const string CodeSend = "code-send";

    /// <summary>The OAuth endpoints and hosted sign-in pages: per client IP.</summary>
    public const string OAuth = "oauth";

    /// <summary>
    /// The UCP service, REST and MCP: per client IP, ahead of everything else. The per-agent limit comes only after
    /// the agent's profile was fetched, so it cannot bound what an unauthenticated caller makes the gateway fetch.
    /// </summary>
    public const string Ucp = "ucp";

    /// <summary>
    /// The page a shopper lands on after paying: per client network. It is anonymous, and a call for a checkout still
    /// awaiting payment makes the gateway read the order from the platform.
    /// </summary>
    public const string PaymentReturn = "payment-return";

    /// <summary>The platform's order webhook: per client network. It is anonymous until its signature is checked.</summary>
    public const string PlatformWebhook = "platform-webhook";
}
