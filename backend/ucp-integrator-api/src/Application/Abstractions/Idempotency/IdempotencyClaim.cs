namespace UcpIntegrator.Application.Abstractions.Idempotency;

/// <param name="Token">For <see cref="IdempotencyClaimOutcome.Claimed"/>: proves ownership of the claim to renew, complete or release it.</param>
public sealed record IdempotencyClaim(IdempotencyClaimOutcome Outcome, StoredResponse? Replay = null, string? Token = null)
{
    public static readonly IdempotencyClaim Mismatch = new(IdempotencyClaimOutcome.PayloadMismatch);
    public static readonly IdempotencyClaim InFlight = new(IdempotencyClaimOutcome.InProgress);
    public static readonly IdempotencyClaim Unavailable = new(IdempotencyClaimOutcome.StoreUnavailable);

    public static IdempotencyClaim Claimed(string token) => new(IdempotencyClaimOutcome.Claimed, Token: token);
}
