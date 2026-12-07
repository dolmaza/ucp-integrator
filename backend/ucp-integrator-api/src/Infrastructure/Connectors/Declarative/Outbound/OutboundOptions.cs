namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;

public sealed class OutboundOptions
{
    public const string SectionName = "Connectors:Outbound";

    /// <summary>
    /// Lets connectors reach loopback and private networks. Off in production (SSRF guard, ADR-0007); on in
    /// local development, where the mock shop sits on the compose network. The host refuses to start with it
    /// outside Development.
    /// </summary>
    public bool AllowPrivateNetworks { get; init; }

    /// <summary>A larger response is refused rather than buffered.</summary>
    public int MaxResponseBytes { get; init; } = 2 * 1024 * 1024;

    /// <summary>How much of a response body a test trace keeps.</summary>
    public int TraceBodyBytes { get; init; } = 64 * 1024;
}
