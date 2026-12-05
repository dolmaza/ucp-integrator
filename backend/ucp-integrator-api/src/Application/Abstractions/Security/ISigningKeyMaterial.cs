namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>
/// Creates and destroys the private halves of the gateway's signing keys. They are sealed in the vault under a
/// reserved namespace that <see cref="IKeyVault"/> cannot reach, so no connector or admin call can read one out.
/// </summary>
public interface ISigningKeyMaterial
{
    /// <summary>Generates an ES256 key pair, seals the private key, and returns the public half.</summary>
    Task<GeneratedSigningKey> GenerateAsync(CancellationToken cancellationToken);

    /// <summary>Erases a private key that will never sign again.</summary>
    Task DestroyAsync(string keyId, CancellationToken cancellationToken);
}
