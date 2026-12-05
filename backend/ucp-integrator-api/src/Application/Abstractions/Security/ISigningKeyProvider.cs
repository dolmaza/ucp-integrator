namespace UcpIntegrator.Application.Abstractions.Security;

public interface ISigningKeyProvider
{
    /// <returns>Null while no key is active, e.g. before the first one is generated.</returns>
    Task<IActiveSigningKey?> GetActiveAsync(CancellationToken cancellationToken);

    /// <summary>Forgets the cached key after a rotation, so this instance signs with the new one at once.</summary>
    void Reset();
}
