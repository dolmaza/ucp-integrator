using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Email;

/// <summary>
/// Emails a shopper (ADR-0008): the code that confirms a first linking, and the notice that an assistant was linked.
/// The first adapter is Brevo transactional email, with the key the SMS adapter uses; the port keeps the provider swappable.
/// </summary>
public interface IEmailSender
{
    /// <summary>Whether the provider has what it needs to send (its credential), so linking can be offered.</summary>
    Task<bool> IsReadyAsync(CancellationToken cancellationToken);

    Task<Result<EmailReceipt>> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}

/// <param name="From">The sender's address, verified with the provider.</param>
/// <param name="FromName">The name shown beside it: the store's.</param>
/// <param name="Text">Plain text; these emails carry no markup.</param>
/// <param name="Tag">What the message is for, for the provider's reports (<c>link_code</c>, <c>link_notice</c>).</param>
public sealed record EmailMessage(string To, string From, string FromName, string Subject, string Text, string Tag);

/// <param name="Reference">The provider's id for the message.</param>
public sealed record EmailReceipt(string Reference);

public static class EmailErrors
{
    public static readonly Error NotConfigured = Error.Failure("Email.NotConfigured", "Email is not set up: store the Brevo API key first.");

    public static readonly Error Rejected = Error.Validation("Email.Rejected", "The email provider refused the message. Check that the sender address is verified with it.");

    public static readonly Error Unavailable = Error.Failure("Email.Unavailable", "The email provider could not be reached.");
}
