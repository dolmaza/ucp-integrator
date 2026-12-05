namespace UcpIntegrator.Application.Abstractions.Idempotency;

public sealed record IdempotencyClaim(IdempotencyClaimOutcome Outcome, StoredResponse? Replay = null)
{
    public static readonly IdempotencyClaim Claimed = new(IdempotencyClaimOutcome.Claimed);
    public static readonly IdempotencyClaim Mismatch = new(IdempotencyClaimOutcome.PayloadMismatch);
    public static readonly IdempotencyClaim InFlight = new(IdempotencyClaimOutcome.InProgress);
    public static readonly IdempotencyClaim Unavailable = new(IdempotencyClaimOutcome.StoreUnavailable);
}
