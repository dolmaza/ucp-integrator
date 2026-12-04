namespace UcpIntegrator.Infrastructure.Identity.Tokens;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; init; } = "ucp-integrator";

    public string Audience { get; init; } = "ucp-integrator-admin";

    public TimeSpan AccessTokenLifetime { get; init; } = TimeSpan.FromMinutes(15);

    public TimeSpan RefreshTokenLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>PEM-encoded EC P-256 private key (ES256). Required outside Development.</summary>
    public string? SigningKeyPem { get; init; }
}
