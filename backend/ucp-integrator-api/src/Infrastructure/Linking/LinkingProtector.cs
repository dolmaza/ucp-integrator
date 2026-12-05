using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Infrastructure.Security.Pii;

namespace UcpIntegrator.Infrastructure.Linking;

internal sealed class LinkingProtector(PiiProtector pii) : ILinkingProtector
{
    public string Seal(string plaintext, string purpose) => pii.Seal(plaintext, purpose);

    public string? Open(string sealedText, string purpose) => pii.Open(sealedText, purpose);

    public string KeyedHash(string value, string purpose) => pii.KeyedHash(value, purpose);
}
