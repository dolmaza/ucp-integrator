namespace UcpIntegrator.Domain.Webhooks;

/// <summary>When a failed delivery is tried again: quickly at first, then backing off, for about a day in all.</summary>
public sealed record WebhookRetryPolicy(IReadOnlyList<TimeSpan> Delays)
{
    public static WebhookRetryPolicy Default { get; } = new(
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(1),
        TimeSpan.FromHours(3),
        TimeSpan.FromHours(6),
        TimeSpan.FromHours(12),
    ]);

    /// <summary>The first attempt and one retry per delay.</summary>
    public int MaxAttempts => Delays.Count + 1;

    /// <returns>The wait before the next attempt, or null when <paramref name="failedAttempts"/> used them all.</returns>
    public TimeSpan? DelayAfter(int failedAttempts) =>
        failedAttempts >= 1 && failedAttempts <= Delays.Count ? Delays[failedAttempts - 1] : null;
}
