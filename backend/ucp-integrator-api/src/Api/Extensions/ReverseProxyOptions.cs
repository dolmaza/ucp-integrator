namespace UcpIntegrator.Api.Extensions;

/// <summary>
/// The TLS-terminating proxy in front of the API (Caddy in the VPS deployment). Behind it the API sees plain http and
/// the proxy's address, so without these settings the profile would advertise http URLs, RFC 9421 <c>@scheme</c> and
/// <c>@target-uri</c> would not match what the agent signed, and every per-IP rate limit would share one bucket.
/// </summary>
public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    /// <summary>Honour <c>X-Forwarded-For</c> and <c>X-Forwarded-Proto</c> from the proxies below.</summary>
    public bool Enabled { get; init; }

    /// <summary>CIDR ranges the proxy connects from, e.g. the compose network <c>172.30.0.0/24</c>. Anything else is ignored.</summary>
    public string[] KnownNetworks { get; init; } = [];

    /// <summary>Single proxy addresses, as an alternative to <see cref="KnownNetworks"/>.</summary>
    public string[] KnownProxies { get; init; } = [];
}
