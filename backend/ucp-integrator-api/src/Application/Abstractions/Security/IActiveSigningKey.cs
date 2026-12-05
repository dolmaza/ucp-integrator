namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>The key the gateway signs with right now.</summary>
public interface IActiveSigningKey
{
    string KeyId { get; }

    /// <summary>ES256 over <paramref name="data"/>, as the fixed-width r||s RFC 9421 §3.3.1 asks for.</summary>
    byte[] Sign(ReadOnlySpan<byte> data);
}
