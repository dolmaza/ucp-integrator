using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Linking;

public static class IdentityLinkingErrors
{
    public static readonly Error StaleSettings = Error.Conflict(
        "IdentityLinking.ChangedConcurrently", "Someone else changed the identity linking settings. Reload and try again.");

    public static readonly Error SenderInvalid = Error.Validation(
        "IdentityLinking.SenderInvalid", "The SMS sender is up to 11 letters and digits, or a number of up to 15 digits.");

    public static readonly Error SenderRequired = Error.Validation(
        "IdentityLinking.SenderRequired", "Set the SMS sender before turning identity linking on.");

    public static readonly Error EmailSenderInvalid = Error.Validation(
        "IdentityLinking.EmailSenderInvalid", "The email sender must be one email address, for example no-reply@yourstore.ge.");

    public static readonly Error EmailSenderRequired = Error.Validation(
        "IdentityLinking.EmailSenderRequired", "Set the address confirmation emails are sent from before switching identity linking on.");

    public static readonly Error SmsLimitsInvalid = Error.Validation(
        "IdentityLinking.SmsLimitsInvalid",
        "The hourly limit must be 10 to 10000 texts, and the countries 1 to 20 calling codes of one to four digits, for example 995.");

    public static readonly Error OtpPolicyInvalid = Error.Validation(
        "IdentityLinking.OtpPolicyInvalid",
        "Codes have 4 to 8 digits and live 60 to 900 seconds; allow 3 to 10 attempts, a resend cooldown of 30 to 600 seconds and 1 to 20 codes a phone an hour.");

    public static readonly Error TokenPolicyInvalid = Error.Validation(
        "IdentityLinking.TokenPolicyInvalid", "Access tokens live 5 to 1440 minutes and refresh tokens 1 to 365 days.");

    public static readonly Error ClientNotFound = Error.NotFound("OAuthClient.NotFound", "There is no such OAuth client.");

    public static readonly Error ClientNameInvalid = Error.Validation(
        "OAuthClient.NameInvalid", $"Give the client a name of at most {OAuthClient.MaxNameLength} characters.");

    public static readonly Error RedirectUrisInvalid = Error.Validation(
        "OAuthClient.RedirectUrisInvalid",
        $"List 1 to {OAuthClient.MaxRedirectUris} redirect URIs: https, http on 127.0.0.1 or [::1], or an app scheme with a dot (com.example.app:/callback); no fragments.");

    public static readonly Error ClientNotConfidential = Error.Validation(
        "OAuthClient.NotConfidential", "A public client has no secret to rotate.");

    public static readonly Error ClientChangedConcurrently = Error.Conflict(
        "OAuthClient.ChangedConcurrently", "Someone else changed this client. Reload and try again.");

    public static readonly Error LinkNotFound = Error.NotFound("IdentityLink.NotFound", "There is no such linked identity.");
}
