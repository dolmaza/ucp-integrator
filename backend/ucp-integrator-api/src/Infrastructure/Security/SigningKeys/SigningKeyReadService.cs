using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.SigningKeys.Dtos;
using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Infrastructure.Security.SigningKeys;

internal sealed class SigningKeyReadService(NpgsqlDataSource dataSource) : ISigningKeyReadService
{
    public async Task<IReadOnlyList<SigningKeyDto>> ListAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<KeyRecord>(new CommandDefinition(
            "select id, x, y, status, created_at, retired_at, published_until, revoked_at from signing_keys order by created_at desc",
            cancellationToken: cancellationToken));
        return [.. rows.Select(r => new SigningKeyDto(
            r.Id, SigningKey.Algorithm, SigningKey.Curve, r.X, r.Y, Enum.Parse<SigningKeyStatus>(r.Status), r.CreatedAt, r.RetiredAt, r.PublishedUntil, r.RevokedAt))];
    }

    private sealed class KeyRecord
    {
        public required string Id { get; init; }

        public required string X { get; init; }

        public required string Y { get; init; }

        public required string Status { get; init; }

        public DateTimeOffset CreatedAt { get; init; }

        public DateTimeOffset? RetiredAt { get; init; }

        public DateTimeOffset? PublishedUntil { get; init; }

        public DateTimeOffset? RevokedAt { get; init; }
    }
}
