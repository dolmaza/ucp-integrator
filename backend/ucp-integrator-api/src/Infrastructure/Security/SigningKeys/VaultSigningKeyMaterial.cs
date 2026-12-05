using System.Buffers.Text;
using System.Security.Cryptography;
using UcpIntegrator.Application.Abstractions.Security;
using UcpIntegrator.Application.Ucp.Signatures;
using UcpIntegrator.Domain.SigningKeys;
using UcpIntegrator.Infrastructure.Security.KeyVault;

namespace UcpIntegrator.Infrastructure.Security.SigningKeys;

/// <summary>Private signing keys, PKCS#8, sealed in the vault's reserved namespace.</summary>
internal sealed class VaultSigningKeyMaterial(VaultStore vault) : ISigningKeyMaterial
{
    public static string SecretName(string keyId) => $"{VaultStore.ReservedPrefix}signing-key:{keyId}";

    public async Task<GeneratedSigningKey> GenerateAsync(CancellationToken cancellationToken)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var point = key.ExportParameters(includePrivateParameters: false).Q;
        var x = Base64Url.EncodeToString(point.X);
        var y = Base64Url.EncodeToString(point.Y);
        var keyId = JwkThumbprint.Of(SigningKey.Curve, x, y);

        var pkcs8 = key.ExportPkcs8PrivateKey();
        try
        {
            await vault.SetAsync(SecretName(keyId), pkcs8, cancellationToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }

        return new GeneratedSigningKey(keyId, x, y);
    }

    public Task DestroyAsync(string keyId, CancellationToken cancellationToken) => vault.DeleteAsync(SecretName(keyId), cancellationToken);

    public async Task<ECDsa?> LoadAsync(string keyId, CancellationToken cancellationToken)
    {
        if (await vault.GetAsync(SecretName(keyId), cancellationToken) is not { } pkcs8)
        {
            return null;
        }

        try
        {
            var key = ECDsa.Create();
            key.ImportPkcs8PrivateKey(pkcs8, out _);
            return key;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }
}
