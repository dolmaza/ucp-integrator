namespace UcpIntegrator.Application.Abstractions.Identity;

public abstract record RefreshTokenRedemption
{
    private RefreshTokenRedemption()
    {
    }

    public sealed record Redeemed(Guid UserId, Guid FamilyId) : RefreshTokenRedemption;

    /// <summary>The token was already consumed: a stolen copy is being replayed (or the legitimate one after theft).</summary>
    public sealed record Reused(Guid UserId, Guid FamilyId) : RefreshTokenRedemption;

    public sealed record Rejected : RefreshTokenRedemption;
}
