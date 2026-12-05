namespace UcpIntegrator.Application.Abstractions.Security;

/// <param name="KeyId">The RFC 7638 thumbprint of the public key.</param>
/// <param name="X">The public point's x coordinate, base64url.</param>
/// <param name="Y">The public point's y coordinate, base64url.</param>
public sealed record GeneratedSigningKey(string KeyId, string X, string Y);
