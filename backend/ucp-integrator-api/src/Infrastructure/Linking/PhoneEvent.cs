namespace UcpIntegrator.Infrastructure.Linking;

/// <summary>A code sent to, or a wrong code entered for, a phone (by its keyed hash), for throttling across sign-ins.</summary>
internal sealed class PhoneEvent
{
    public Guid Id { get; init; }

    public required string PhoneHash { get; init; }

    public required string Kind { get; init; }

    public DateTimeOffset At { get; init; }
}
