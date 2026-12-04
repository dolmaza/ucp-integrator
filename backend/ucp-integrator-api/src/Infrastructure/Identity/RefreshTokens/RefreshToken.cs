namespace UcpIntegrator.Infrastructure.Identity.RefreshTokens;

public sealed class RefreshToken
{
    public Guid Id { get; init; }

    public Guid UserId { get; init; }

    /// <summary>Every token minted by rotating one login shares a family; reuse of any member revokes all of them.</summary>
    public Guid FamilyId { get; init; }

    /// <summary>SHA-256 of the raw token. The raw value is only ever held by the client.</summary>
    public required byte[] TokenHash { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? ConsumedAt { get; init; }

    public DateTimeOffset? RevokedAt { get; init; }
}
