namespace UcpIntegrator.Application.Ucp.Signatures;

public enum SignatureOutcome
{
    /// <summary>Neither <c>Signature</c> nor <c>Signature-Input</c> was sent.</summary>
    NotSigned,

    /// <summary>At least one signature verified against a key the agent's profile publishes.</summary>
    Verified,

    /// <summary>Signatures were sent and none verified.</summary>
    Failed,
}
