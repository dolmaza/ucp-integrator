using Dapper;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Linking;

namespace UcpIntegrator.Infrastructure.Linking;

internal sealed class PhoneThrottle(NpgsqlDataSource dataSource) : IPhoneThrottle
{
    public async Task<int> CountAsync(string phoneHash, PhoneEventKind kind, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "select count(*) from phone_events where phone_hash = @phoneHash and kind = @kind and at >= @since",
            new { phoneHash, kind = kind.ToString(), since },
            cancellationToken: cancellationToken));
    }

    public async Task<int> CountAllAsync(PhoneEventKind kind, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "select count(*) from phone_events where kind = @kind and at >= @since",
            new { kind = kind.ToString(), since },
            cancellationToken: cancellationToken));
    }

    public async Task RecordAsync(string phoneHash, PhoneEventKind kind, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "insert into phone_events (id, phone_hash, kind, at) values (@id, @phoneHash, @kind, @at)",
            new { id = Guid.CreateVersion7(), phoneHash, kind = kind.ToString(), at },
            cancellationToken: cancellationToken));
    }
}
