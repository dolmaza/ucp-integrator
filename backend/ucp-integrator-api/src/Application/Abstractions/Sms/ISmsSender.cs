using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Sms;

/// <summary>Texts a shopper (ADR-0008). The first adapter is Brevo transactional SMS; the port keeps the provider swappable.</summary>
public interface ISmsSender
{
    /// <summary>Whether the provider has what it needs to send (its credential), so linking can be offered.</summary>
    Task<bool> IsReadyAsync(CancellationToken cancellationToken);

    Task<Result<SmsReceipt>> SendAsync(SmsMessage message, CancellationToken cancellationToken);
}

/// <param name="To">E.164, with the leading <c>+</c>.</param>
/// <param name="Sender">The sender ID the shopper sees.</param>
/// <param name="Tag">What the message is for, for the provider's reports (<c>otp</c>, <c>saved_card</c>, <c>test</c>).</param>
public sealed record SmsMessage(string To, string Sender, string Text, string Tag);

/// <param name="Reference">The provider's id for the message.</param>
public sealed record SmsReceipt(string Reference);

public static class SmsErrors
{
    public static readonly Error NotConfigured = Error.Failure("Sms.NotConfigured", "SMS is not set up: store the Brevo API key first.");

    public static readonly Error Rejected = Error.Validation("Sms.Rejected", "The SMS provider refused the message. Check the sender and the number.");

    public static readonly Error Unavailable = Error.Failure("Sms.Unavailable", "The SMS provider could not be reached or is out of credit.");
}
