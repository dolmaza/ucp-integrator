namespace UcpIntegrator.Application.Abstractions.Security;

public enum JwkVerification
{
    Valid,
    Invalid,

    /// <summary>The key's type, curve or algorithm is one this gateway cannot verify (signatures.md: algorithm_unsupported).</summary>
    Unsupported,
}
