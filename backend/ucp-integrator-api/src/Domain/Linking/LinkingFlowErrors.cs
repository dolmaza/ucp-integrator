using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Linking;

/// <summary>Why a step of the shopper's sign-in did not go ahead. The hosted pages turn each into a sentence.</summary>
public static class LinkingFlowErrors
{
    public static readonly Error NotOpen = Error.Conflict("Linking.NotOpen", "This sign-in has ended. Start again from your assistant.");

    public static readonly Error TooManyCodes = Error.Conflict("Linking.TooManyCodes", "Too many codes were sent for this sign-in.");

    public static readonly Error ResendTooSoon = Error.Conflict("Linking.ResendTooSoon", "Wait a little before asking for another code.");

    public static readonly Error PhoneThrottled = Error.Conflict("Linking.PhoneThrottled", "Too many codes for this phone. Try again later.");

    public static readonly Error PhoneInvalid = Error.Validation("Linking.PhoneInvalid", "Enter a mobile number with its country code.");

    public static readonly Error PhoneCountry = Error.Validation("Linking.PhoneCountry", "Codes are not texted to numbers of that country.");

    public static readonly Error SmsBudget = Error.Failure("Linking.SmsBudget", "Too many codes were texted in the last hour. Try again later.");

    public static readonly Error EmailFailed = Error.Failure("Linking.EmailFailed", "The confirmation email could not be sent. Try again in a moment.");

    public static readonly Error SmsFailed = Error.Failure("Linking.SmsFailed", "The code could not be sent. Try again in a moment.");

    public static readonly Error CodeWrong = Error.Validation("Linking.CodeWrong", "That code is not right.");

    public static readonly Error CodeExpired = Error.Validation("Linking.CodeExpired", "That code has expired. Ask for a new one.");

    public static readonly Error TooManyAttempts = Error.Conflict("Linking.TooManyAttempts", "Too many wrong codes.");

    public static readonly Error CodeInvalid = Error.Validation("Linking.CodeInvalid", "The authorization code is invalid or expired.");

    public static readonly Error CodeReused = Error.Conflict("Linking.CodeReused", "The authorization code was already used.");
}
