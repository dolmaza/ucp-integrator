using Microsoft.EntityFrameworkCore;
using Npgsql;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Infrastructure.Persistence;

internal sealed class UnitOfWork(UcpIntegratorDbContext db) : IUnitOfWork
{
    public async Task<Result> SaveChangesAsync(Error onConflict, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure(onConflict);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Result.Failure(onConflict);
        }
    }
}
