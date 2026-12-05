namespace UcpIntegrator.Application.Ucp.Signatures;

public sealed record SignedResponseHeaders(string ContentDigest, string SignatureInput, string Signature);
