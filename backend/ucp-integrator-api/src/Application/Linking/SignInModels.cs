using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Application.Linking;

/// <summary>The query parameters of <c>GET /oauth/authorize</c>.</summary>
public sealed record AuthorizeParameters(
    string? ResponseType, string? ClientId, string? RedirectUri, string? Scope, string? State, string? CodeChallenge, string? CodeChallengeMethod,
    string? UiLocales);

public abstract record AuthorizeOutcome
{
    private AuthorizeOutcome()
    {
    }

    /// <summary>The request cannot be trusted with a redirect: show the shopper a page instead.</summary>
    public sealed record ShowError(SignInProblem Problem) : AuthorizeOutcome;

    /// <summary>Send the browser back to the agent with an error.</summary>
    public sealed record RedirectTo(string Url) : AuthorizeOutcome;

    public sealed record Started(AuthorizationRequestId Id) : AuthorizeOutcome;
}

public enum SignInStep
{
    Phone,
    Code,

    /// <summary>A first linking: the code emailed to the store account's address.</summary>
    Email,
    Consent,
    Ended,
}

/// <summary>Something to tell the shopper; the hosted pages hold the sentence for each key in every language.</summary>
public readonly record struct SignInProblem(string Key)
{
    public static readonly SignInProblem UnknownClient = new("unknown_client");
    public static readonly SignInProblem BadRedirect = new("bad_redirect");
    public static readonly SignInProblem Unavailable = new("unavailable");
    public static readonly SignInProblem PhoneInvalid = new("phone_invalid");
    public static readonly SignInProblem PhoneThrottled = new("phone_throttled");
    public static readonly SignInProblem SmsFailed = new("sms_failed");

    /// <summary>The phone's country is not one codes are texted to.</summary>
    public static readonly SignInProblem PhoneCountry = new("phone_country");

    /// <summary>The hour's limit on texts is reached, for every phone.</summary>
    public static readonly SignInProblem SmsBudget = new("sms_budget");
    public static readonly SignInProblem CodeWrong = new("code_wrong");
    public static readonly SignInProblem CodeExpired = new("code_expired");
    public static readonly SignInProblem TooManyAttempts = new("too_many_attempts");

    /// <summary>Too many wrong codes for this phone in the last hour, over all its sign-ins.</summary>
    public static readonly SignInProblem PhoneWrongCodes = new("phone_wrong_codes");

    /// <summary>The sign-in changed while this request was handled; nothing was done with it.</summary>
    public static readonly SignInProblem TryAgain = new("try_again");
    public static readonly SignInProblem TooManyCodes = new("too_many_codes");
    public static readonly SignInProblem ResendTooSoon = new("resend_too_soon");
    public static readonly SignInProblem NoAccount = new("no_account");

    /// <summary>The store account has no usable email address to confirm a first linking with.</summary>
    public static readonly SignInProblem NoEmail = new("no_email");
    public static readonly SignInProblem EmailFailed = new("email_failed");
    public static readonly SignInProblem Ended = new("ended");

    public static SignInProblem From(Error error) =>
        error == LinkingFlowErrors.CodeWrong ? CodeWrong
        : error == LinkingFlowErrors.CodeExpired ? CodeExpired
        : error == LinkingFlowErrors.TooManyAttempts ? TooManyAttempts
        : error == LinkingFlowErrors.TooManyCodes ? TooManyCodes
        : error == LinkingFlowErrors.ResendTooSoon ? ResendTooSoon
        : error == LinkingFlowErrors.PhoneThrottled ? PhoneThrottled
        : Ended;
}

/// <param name="RedirectUri">Where the decision sends the browser; the page's form-action allows it.</param>
/// <param name="ResendInSeconds">How long until another code may be sent; 0 when it may be now.</param>
public sealed record SignInView(
    AuthorizationRequestId Id,
    SignInStep Step,
    string Locale,
    string ClientName,
    string StoreName,
    string? PrivacyUrl,
    string? TermsUrl,
    string? MaskedPhone,
    IReadOnlyList<string> Scopes,
    int CodeLength,
    int ResendInSeconds,
    SignInProblem? Problem,
    string RedirectUri,
    string? MaskedEmail = null);

/// <summary>Authorization responses to the agent's redirect URI, each with <c>iss</c> (RFC 9207) and the agent's <c>state</c>.</summary>
public static class AuthorizationResponses
{
    public static string Code(string redirectUri, string code, string? state, string issuer) =>
        Append(redirectUri, [("code", code), ("state", state), ("iss", issuer)]);

    public static string Error(string redirectUri, string error, string description, string? state, string issuer) =>
        Append(redirectUri, [("error", error), ("error_description", description), ("state", state), ("iss", issuer)]);

    private static string Append(string redirectUri, IEnumerable<(string Name, string? Value)> parameters)
    {
        var query = string.Join('&', parameters.Where(p => p.Value is not null).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}"));
        return redirectUri + (redirectUri.Contains('?', StringComparison.Ordinal) ? "&" : "?") + query;
    }
}
