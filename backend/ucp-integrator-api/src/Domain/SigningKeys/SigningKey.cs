using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.SigningKeys;

/// <summary>
/// One of the gateway's own ES256 keys (ADR-0007): the public half is published in the profile's <c>keys[]</c>, the
/// private half lives in the key vault. The id is the key's RFC 7638 thumbprint, so the same <c>kid</c> also serves
/// Web Bot Auth verifiers. Rotation follows signatures.md, Key Rotation: the new key is published and signs at once,
/// and the old one stays published through a grace period so signatures made just before still verify.
/// </summary>
public sealed class SigningKey : AggregateRoot<string>
{
    public const string Algorithm = "ES256";
    public const string Curve = "P-256";

    private SigningKey(string id, string x, string y, DateTimeOffset now)
        : base(id)
    {
        X = x;
        Y = y;
        Status = SigningKeyStatus.Active;
        CreatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private SigningKey()
        : base(string.Empty)
    {
        X = string.Empty;
        Y = string.Empty;
    }

    /// <summary>The public point's coordinates, base64url, as a JWK carries them.</summary>
    public string X { get; }

    public string Y { get; }

    public SigningKeyStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? RetiredAt { get; private set; }

    /// <summary>Until when a retired key stays in <c>keys[]</c>.</summary>
    public DateTimeOffset? PublishedUntil { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public int Revision { get; private set; } = 1;

    public static SigningKey Create(string thumbprint, string x, string y, DateTimeOffset now) => new(thumbprint, x, y, now);

    public bool IsPublishedAt(DateTimeOffset now) =>
        Status == SigningKeyStatus.Active || (Status == SigningKeyStatus.Retired && now < PublishedUntil);

    /// <summary>Stops signing with this key; it stays published for <paramref name="grace"/>.</summary>
    public Result Retire(DateTimeOffset now, TimeSpan grace)
    {
        if (Status != SigningKeyStatus.Active)
        {
            return Result.Failure(SigningKeyErrors.NotActive);
        }

        Status = SigningKeyStatus.Retired;
        RetiredAt = now;
        PublishedUntil = now + grace;
        Revision++;
        return Result.Success();
    }

    /// <summary>Withdraws a key that no longer signs; revoking again is a no-op.</summary>
    public Result Revoke(DateTimeOffset now)
    {
        switch (Status)
        {
            case SigningKeyStatus.Active:
                return Result.Failure(SigningKeyErrors.ActiveCannotBeRevoked);
            case SigningKeyStatus.Revoked:
                return Result.Success();
            default:
                Status = SigningKeyStatus.Revoked;
                RevokedAt = now;
                PublishedUntil = now;
                Revision++;
                return Result.Success();
        }
    }
}
