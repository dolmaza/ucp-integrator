using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Application.SigningKeys.Dtos;

public sealed record SigningKeyDto(
    string KeyId,
    string Algorithm,
    string Curve,
    string X,
    string Y,
    SigningKeyStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RetiredAt,
    DateTimeOffset? PublishedUntil,
    DateTimeOffset? RevokedAt)
{
    public bool IsPublishedAt(DateTimeOffset now) =>
        Status == SigningKeyStatus.Active || (Status == SigningKeyStatus.Retired && now < PublishedUntil);

    public static SigningKeyDto From(SigningKey key) => new(
        key.Id, SigningKey.Algorithm, SigningKey.Curve, key.X, key.Y, key.Status, key.CreatedAt, key.RetiredAt, key.PublishedUntil, key.RevokedAt);
}
