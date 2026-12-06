namespace UcpIntegrator.Application.Abstractions.Linking;

/// <summary>
/// Counts codes sent to, and wrong codes entered for, a phone across sign-ins, so neither SMS pumping nor guessing
/// can go on by starting over. Records are written at once, outside the request's unit of work.
/// </summary>
public interface IPhoneThrottle
{
    Task<int> CountAsync(string phoneHash, PhoneEventKind kind, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Events of <paramref name="kind"/> over all phones: what the hourly limit on texts is held against.</summary>
    Task<int> CountAllAsync(PhoneEventKind kind, DateTimeOffset since, CancellationToken cancellationToken);

    Task RecordAsync(string phoneHash, PhoneEventKind kind, DateTimeOffset at, CancellationToken cancellationToken);
}

public enum PhoneEventKind
{
    CodeSent,
    CodeFailed,
}
