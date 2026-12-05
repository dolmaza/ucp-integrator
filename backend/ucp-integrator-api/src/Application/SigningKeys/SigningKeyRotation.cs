using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.SigningKeys;

namespace UcpIntegrator.Application.SigningKeys;

/// <summary>Brings a new key in and retires the active one, as one change (signatures.md, Key Rotation).</summary>
internal sealed class SigningKeyRotation(
    ISigningKeyRepository keys, ISigningKeyMaterial material, ISigningKeyProvider provider, IUnitOfWork unitOfWork, TimeProvider clock)
{
    /// <param name="onlyIfNone">Generate only when no key is active (first start); otherwise do nothing.</param>
    /// <returns>The new key, or null when <paramref name="onlyIfNone"/> found one already active.</returns>
    public async Task<Result<SigningKey?>> RotateAsync(TimeSpan grace, bool onlyIfNone, CancellationToken cancellationToken)
    {
        var current = await keys.GetActiveAsync(cancellationToken);
        if (current is not null && onlyIfNone)
        {
            return Result.Success<SigningKey?>(null);
        }

        var now = clock.GetUtcNow();
        var generated = await material.GenerateAsync(cancellationToken);
        if (current is not null)
        {
            current.Retire(now, grace);
        }

        var key = SigningKey.Create(generated.KeyId, generated.X, generated.Y, now);
        keys.Add(key);
        var saved = await unitOfWork.SaveChangesAsync(SigningKeyErrors.ChangedConcurrently, cancellationToken);
        if (saved.IsFailure)
        {
            await material.DestroyAsync(generated.KeyId, CancellationToken.None);
            return saved.Error;
        }

        // The retired key never signs again; only its public half stays published.
        if (current is not null)
        {
            await material.DestroyAsync(current.Id, CancellationToken.None);
        }

        provider.Reset();
        return key;
    }
}
