using System.Security.Cryptography;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace UcpIntegrator.Infrastructure.Identity.Tokens;

internal sealed partial class JwtSigningKey : IDisposable
{
    private readonly ECDsa _ecdsa;

    public JwtSigningKey(IOptions<JwtOptions> options, IHostEnvironment environment, ILogger<JwtSigningKey> logger)
    {
        _ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        if (!string.IsNullOrWhiteSpace(options.Value.SigningKeyPem))
        {
            _ecdsa.ImportFromPem(options.Value.SigningKeyPem);
        }
        else if (environment.IsDevelopment())
        {
            LogEphemeralKey(logger);
        }
        else
        {
            _ecdsa.Dispose();
            throw new InvalidOperationException($"{JwtOptions.SectionName}:{nameof(JwtOptions.SigningKeyPem)} must be configured.");
        }

        SecurityKey = new ECDsaSecurityKey(_ecdsa)
        {
            KeyId = Base64UrlEncoder.Encode(SHA256.HashData(_ecdsa.ExportSubjectPublicKeyInfo()))[..16],
        };
    }

    public ECDsaSecurityKey SecurityKey { get; }

    public void Dispose() => _ecdsa.Dispose();

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "No JWT signing key configured; using an ephemeral development key. Sessions end when the API restarts.")]
    private static partial void LogEphemeralKey(ILogger logger);
}
