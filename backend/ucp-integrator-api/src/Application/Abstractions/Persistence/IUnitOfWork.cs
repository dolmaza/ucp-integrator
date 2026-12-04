using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Persistence;

public interface IUnitOfWork
{
    /// <summary>Commits tracked changes; a write that lost an optimistic-concurrency race fails with <paramref name="onConflict"/>.</summary>
    Task<Result> SaveChangesAsync(Error onConflict, CancellationToken cancellationToken);
}
