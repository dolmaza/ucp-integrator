namespace UcpIntegrator.Domain.SigningKeys;

public enum SigningKeyStatus
{
    /// <summary>Signs everything the gateway signs, and is published. Exactly one key is active.</summary>
    Active,

    /// <summary>Replaced by a newer key: no longer signs, but stays published until its grace period ends.</summary>
    Retired,

    /// <summary>Withdrawn at once, e.g. after a compromise: neither signs nor is published.</summary>
    Revoked,
}
