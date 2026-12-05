using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>The outcome of checking a request's RFC 9421 signatures.</summary>
public sealed record SignatureVerification
{
    private SignatureVerification(SignatureOutcome outcome, string? keyId, Error? error)
    {
        Outcome = outcome;
        KeyId = keyId;
        Error = error;
    }

    public SignatureOutcome Outcome { get; }

    /// <summary>The <c>kid</c> of the key that verified.</summary>
    public string? KeyId { get; }

    public Error? Error { get; }

    public static SignatureVerification NotSigned { get; } = new(SignatureOutcome.NotSigned, null, null);

    public static SignatureVerification Verified(string keyId) => new(SignatureOutcome.Verified, keyId, null);

    public static SignatureVerification Failed(Error error) => new(SignatureOutcome.Failed, null, error);
}
