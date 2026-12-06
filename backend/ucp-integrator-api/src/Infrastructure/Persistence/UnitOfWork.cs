using Microsoft.EntityFrameworkCore;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Persistence;

internal sealed class UnitOfWork(UcpIntegratorDbContext db, DomainEventDispatcher events) : IUnitOfWork
{
    public async Task<Result> SaveChangesAsync(Error onConflict, CancellationToken cancellationToken)
    {
        try
        {
            await events.DispatchAsync(db, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            // A store that had to run a statement of its own in this unit of work opened a transaction for it
            // (OAuthTokenStore.RevokeLinkTokensAsync): it commits with the tracked changes, or not at all.
            if (db.Database.CurrentTransaction is { } transaction)
            {
                await transaction.CommitAsync(cancellationToken);
                await transaction.DisposeAsync();
            }

            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            await RollBackAsync(cancellationToken);
            return Result.Failure(onConflict);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await RollBackAsync(cancellationToken);
            return Result.Failure(onConflict);
        }
    }

    private async Task RollBackAsync(CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is { } transaction)
        {
            await transaction.RollbackAsync(cancellationToken);
            await transaction.DisposeAsync();
        }
    }
}
