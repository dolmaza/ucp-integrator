namespace UcpIntegrator.Application.Orders;

public sealed class OrderOptions
{
    public const string SectionName = "Orders";

    /// <summary>
    /// How long a placed order may wait unpaid (the buyer away on the payment page, or a payment that failed) before
    /// it is canceled on the platform and its stock released (PLAN §3.3, step 7).
    /// </summary>
    public TimeSpan PendingOrderTimeout { get; init; } = TimeSpan.FromHours(1);

    /// <summary>How many stale pending orders one sweep cancels; the rest wait for the next.</summary>
    public int PendingOrderBatchSize { get; init; } = 50;
}
