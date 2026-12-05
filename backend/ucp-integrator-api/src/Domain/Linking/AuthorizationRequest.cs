using System.Security.Cryptography;
using System.Text;
using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;

namespace UcpIntegrator.Domain.Linking;

/// <summary>
/// One shopper signing in to link their account (ADR-0008, ADR-0015): the agent's validated authorization request,
/// then the phone, the texted one-time code, the shopper's consent and the authorization code. Codes and secrets
/// are held only as SHA-256 hashes; the phone is sealed by the caller. It is bound to the browser that started it.
/// </summary>
public sealed class AuthorizationRequest : AggregateRoot<AuthorizationRequestId>
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromSeconds(60);
    public const int MaxCodesPerRequest = 5;
    public const int MaxStateLength = 1024;

    private AuthorizationRequest(
        AuthorizationRequestId id, OAuthClientId clientId, AgentId agentId, string redirectUri, string[] scopes, string? state, string codeChallenge,
        string locale, string browserBindingHash, DateTimeOffset now)
        : base(id)
    {
        ClientId = clientId;
        AgentId = agentId;
        RedirectUri = redirectUri;
        Scopes = scopes;
        State = state;
        CodeChallenge = codeChallenge;
        Locale = locale;
        BrowserBindingHash = browserBindingHash;
        CreatedAt = now;
        UpdatedAt = now;
        ExpiresAt = now + Lifetime;
    }

    /// <summary>For EF Core materialization.</summary>
    private AuthorizationRequest()
        : base(default)
    {
        RedirectUri = string.Empty;
        CodeChallenge = string.Empty;
        Locale = string.Empty;
        BrowserBindingHash = string.Empty;
    }

    public OAuthClientId ClientId { get; }

    public AgentId AgentId { get; }

    public string RedirectUri { get; }

    public string[] Scopes { get; } = [];

    public string? State { get; }

    /// <summary>The PKCE S256 challenge.</summary>
    public string CodeChallenge { get; }

    public string Locale { get; private set; }

    /// <summary>Hash of the secret in the cookie of the browser that started the sign-in.</summary>
    public string BrowserBindingHash { get; }

    public AuthorizationRequestStatus Status { get; private set; } = AuthorizationRequestStatus.AwaitingPhone;

    public string? PhoneHash { get; private set; }

    public string? SealedPhone { get; private set; }

    /// <summary>The phone as the shopper may see it again, most digits hidden.</summary>
    public string? MaskedPhone { get; private set; }

    public string? OtpHash { get; private set; }

    public DateTimeOffset? OtpSentAt { get; private set; }

    public DateTimeOffset? OtpExpiresAt { get; private set; }

    public int OtpSends { get; private set; }

    public int OtpFailures { get; private set; }

    /// <summary>The proven phone has no customer at the store; the shopper may try another.</summary>
    public bool NoAccountForPhone { get; private set; }

    public string? CustomerRef { get; private set; }

    /// <summary>The customer's details as the platform gave them, sealed by the caller.</summary>
    public string? SealedProfile { get; private set; }

    public string? CodeHash { get; private set; }

    public DateTimeOffset? CodeExpiresAt { get; private set; }

    public IdentityLinkId? LinkId { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; }

    public int Revision { get; private set; } = 1;

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAt;

    /// <summary>Still waiting on the shopper: not yet decided, failed or past its lifetime.</summary>
    public bool IsOpen(DateTimeOffset now) =>
        !IsExpired(now) && Status is AuthorizationRequestStatus.AwaitingPhone or AuthorizationRequestStatus.AwaitingCode or AuthorizationRequestStatus.AwaitingConsent;

    public static AuthorizationRequest Start(
        OAuthClient client, string redirectUri, IReadOnlyList<string> scopes, string? state, string codeChallenge, string locale,
        string browserBindingHash, DateTimeOffset now) =>
        new(AuthorizationRequestId.New(), client.Id, client.AgentId, redirectUri, [.. scopes], state, codeChallenge, locale, browserBindingHash, now);

    public bool IsBoundTo(string browserBindingHash) => FixedTimeEquals(BrowserBindingHash, browserBindingHash);

    public void ChangeLocale(string locale, DateTimeOffset now)
    {
        Locale = locale;
        Touch(now);
    }

    /// <summary>When the next code may be sent for the same phone.</summary>
    public DateTimeOffset? NextCodeAllowedAt(TimeSpan cooldown) => OtpSentAt is { } sent ? sent + cooldown : null;

    /// <summary>Whether a code may be texted to the phone now: the sign-in is at the phone or code step, under its code cap, past the cooldown.</summary>
    public Result CanSendCode(string phoneHash, TimeSpan cooldown, DateTimeOffset now)
    {
        if (!IsOpen(now) || Status == AuthorizationRequestStatus.AwaitingConsent)
        {
            return Result.Failure(LinkingFlowErrors.NotOpen);
        }

        if (OtpSends >= MaxCodesPerRequest)
        {
            return Result.Failure(LinkingFlowErrors.TooManyCodes);
        }

        return string.Equals(PhoneHash, phoneHash, StringComparison.Ordinal) && NextCodeAllowedAt(cooldown) is { } next && now < next
            ? Result.Failure(LinkingFlowErrors.ResendTooSoon)
            : Result.Success();
    }

    /// <summary>Records a code texted to the phone. A different phone starts over; the same phone may have a fresh code after the cooldown.</summary>
    public Result CodeSent(string phoneHash, string sealedPhone, string maskedPhone, string otpHash, TimeSpan otpLifetime, TimeSpan cooldown, DateTimeOffset now)
    {
        var allowed = CanSendCode(phoneHash, cooldown, now);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        PhoneHash = phoneHash;
        SealedPhone = sealedPhone;
        MaskedPhone = maskedPhone;
        OtpHash = otpHash;
        OtpSentAt = now;
        OtpExpiresAt = now + otpLifetime;
        OtpSends++;
        NoAccountForPhone = false;
        Status = AuthorizationRequestStatus.AwaitingCode;
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// The code recorded by <see cref="CodeSent"/> was never delivered: it can no longer be used and the shopper is back
    /// at the phone step, free to try again at once. The send still counts towards <see cref="MaxCodesPerRequest"/>.
    /// </summary>
    public void CodeNotDelivered(DateTimeOffset now)
    {
        OtpHash = null;
        OtpSentAt = null;
        OtpExpiresAt = null;
        Status = AuthorizationRequestStatus.AwaitingPhone;
        Touch(now);
    }

    /// <summary>Checks the code the shopper typed. Each wrong code counts; after <paramref name="maxAttempts"/> the sign-in fails.</summary>
    public Result VerifyCode(string otpHash, int maxAttempts, DateTimeOffset now)
    {
        if (!IsOpen(now) || Status != AuthorizationRequestStatus.AwaitingCode || OtpHash is null)
        {
            return Result.Failure(LinkingFlowErrors.NotOpen);
        }

        if (now >= OtpExpiresAt)
        {
            return Result.Failure(LinkingFlowErrors.CodeExpired);
        }

        if (FixedTimeEquals(OtpHash, otpHash))
        {
            OtpHash = null;
            Touch(now);
            return Result.Success();
        }

        OtpFailures++;
        if (OtpFailures >= maxAttempts)
        {
            OtpHash = null;
            Status = AuthorizationRequestStatus.Failed;
        }

        Touch(now);
        return Result.Failure(Status == AuthorizationRequestStatus.Failed ? LinkingFlowErrors.TooManyAttempts : LinkingFlowErrors.CodeWrong);
    }

    /// <summary>The proven phone belongs to <paramref name="customerRef"/>: ask the shopper to consent.</summary>
    public void PhoneProven(string customerRef, string sealedProfile, DateTimeOffset now)
    {
        CustomerRef = customerRef;
        SealedProfile = sealedProfile;
        Status = AuthorizationRequestStatus.AwaitingConsent;
        Touch(now);
    }

    /// <summary>The proven phone has no store account: the shopper may give another phone.</summary>
    public void PhoneHasNoAccount(DateTimeOffset now)
    {
        NoAccountForPhone = true;
        Status = AuthorizationRequestStatus.AwaitingPhone;
        Touch(now);
    }

    /// <summary>Back to the phone step, to use a different number.</summary>
    public Result ChangePhone(DateTimeOffset now)
    {
        if (!IsOpen(now) || Status == AuthorizationRequestStatus.AwaitingConsent)
        {
            return Result.Failure(LinkingFlowErrors.NotOpen);
        }

        OtpHash = null;
        Status = AuthorizationRequestStatus.AwaitingPhone;
        Touch(now);
        return Result.Success();
    }

    public Result Approve(string codeHash, DateTimeOffset now)
    {
        if (!IsOpen(now) || Status != AuthorizationRequestStatus.AwaitingConsent)
        {
            return Result.Failure(LinkingFlowErrors.NotOpen);
        }

        CodeHash = codeHash;
        CodeExpiresAt = now + CodeLifetime;
        Status = AuthorizationRequestStatus.Approved;
        Touch(now);
        return Result.Success();
    }

    public Result Deny(DateTimeOffset now)
    {
        if (!IsOpen(now))
        {
            return Result.Failure(LinkingFlowErrors.NotOpen);
        }

        Status = AuthorizationRequestStatus.Denied;
        Touch(now);
        return Result.Success();
    }

    /// <summary>
    /// Exchanges the authorization code (single use). A second exchange means the code leaked: the caller revokes
    /// whatever the first one issued (RFC 6749 §4.1.2).
    /// </summary>
    public Result Redeem(IdentityLinkId linkId, DateTimeOffset now)
    {
        if (Status == AuthorizationRequestStatus.Completed)
        {
            Status = AuthorizationRequestStatus.Failed;
            Touch(now);
            return Result.Failure(LinkingFlowErrors.CodeReused);
        }

        if (Status != AuthorizationRequestStatus.Approved || now >= CodeExpiresAt)
        {
            return Result.Failure(LinkingFlowErrors.CodeInvalid);
        }

        // The code's hash stays, so a second exchange of it is recognised as a replay.
        LinkId = linkId;
        SealedProfile = null;
        SealedPhone = null;
        Status = AuthorizationRequestStatus.Completed;
        Touch(now);
        return Result.Success();
    }

    private void Touch(DateTimeOffset now)
    {
        UpdatedAt = now;
        Revision++;
    }

    private static bool FixedTimeEquals(string? left, string right) =>
        left is not null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));
}
