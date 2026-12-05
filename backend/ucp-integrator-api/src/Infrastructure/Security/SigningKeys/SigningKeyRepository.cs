using Microsoft.EntityFrameworkCore;
using UcpIntegrator.Domain.SigningKeys;
using UcpIntegrator.Infrastructure.Persistence;

namespace UcpIntegrator.Infrastructure.Security.SigningKeys;

internal sealed class SigningKeyRepository(UcpIntegratorDbContext db) : ISigningKeyRepository
{
    public Task<SigningKey?> GetAsync(string keyId, CancellationToken cancellationToken) =>
        db.SigningKeys.SingleOrDefaultAsync(k => k.Id == keyId, cancellationToken);

    public Task<SigningKey?> GetActiveAsync(CancellationToken cancellationToken) =>
        db.SigningKeys.SingleOrDefaultAsync(k => k.Status == SigningKeyStatus.Active, cancellationToken);

    public void Add(SigningKey key) => db.SigningKeys.Add(key);
}
