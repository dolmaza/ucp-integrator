using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Linking;

/// <summary>
/// Whether shoppers can link their store account to an agent (ADR-0008), and the policy of the SMS one-time code
/// they sign in with. Off by default. One per deployment.
/// </summary>
public sealed class IdentityLinkingSettings : AggregateRoot<Guid>
{
    public const int MaxAlphanumericSenderLength = 11;
    public const int MaxNumericSenderLength = 15;
    public const int MaxEmailLength = 254;
    public const int MaxCountryCodes = 20;
    public const string DefaultCountryCode = "995";

    private IdentityLinkingSettings(Guid id)
        : base(id)
    {
    }

    /// <summary>For EF Core materialization.</summary>
    private IdentityLinkingSettings()
        : base(Guid.Empty)
    {
    }

    public bool Enabled { get; private set; }

    /// <summary>The SMS sender ID shoppers see: up to 11 letters and digits, or a number of up to 15 digits.</summary>
    public string? SmsSender { get; private set; }

    /// <summary>
    /// The address confirmation emails are sent from; it must be a sender verified with the email provider. A shopper
    /// linking for the first time confirms a code emailed to their store account (ADR-0008).
    /// </summary>
    public string? EmailSender { get; private set; }

    public int CodeLength { get; private set; } = 6;

    public int CodeLifetimeSeconds { get; private set; } = 300;

    /// <summary>Wrong codes one sign-in may enter before it is closed.</summary>
    public int MaxCodeAttempts { get; private set; } = 5;

    public int ResendCooldownSeconds { get; private set; } = 60;

    /// <summary>Codes sent to one phone in an hour, across sign-ins; also how many wrong codes lock it out for that hour.</summary>
    public int MaxCodesPerPhonePerHour { get; private set; } = 5;

    /// <summary>
    /// Sign-in codes texted in an hour, over all phones. Texts cost money, and a stranger can ask for one: this is
    /// the most that an hour of abuse can spend. Reaching it stops new codes until the hour has passed.
    /// </summary>
    public int MaxSmsPerHour { get; private set; } = 200;

    /// <summary>
    /// Country calling codes (digits, no <c>+</c>) a code may be texted to. Georgia only by default: texts abroad cost
    /// the most and are what SMS pumping aims at.
    /// </summary>
    public string[] AllowedCountryCodes { get; private set; } = [DefaultCountryCode];

    public int AccessTokenLifetimeMinutes { get; private set; } = 60;

    public int RefreshTokenLifetimeDays { get; private set; } = 90;

    /// <summary>Text the buyer after every saved-card charge made without them (ADR-0006).</summary>
    public bool NotifySavedCardCharges { get; private set; } = true;

    public int Revision { get; private set; } = 1;

    public DateTimeOffset UpdatedAt { get; private set; }

    public static IdentityLinkingSettings Defaults() => new();

    public static IdentityLinkingSettings Create(DateTimeOffset now) => new(Guid.CreateVersion7()) { UpdatedAt = now, Revision = 0 };

    public TimeSpan CodeLifetime => TimeSpan.FromSeconds(CodeLifetimeSeconds);

    public TimeSpan ResendCooldown => TimeSpan.FromSeconds(ResendCooldownSeconds);

    public TimeSpan AccessTokenLifetime => TimeSpan.FromMinutes(AccessTokenLifetimeMinutes);

    public TimeSpan RefreshTokenLifetime => TimeSpan.FromDays(RefreshTokenLifetimeDays);

    public Result EnsureRevision(int expectedRevision) =>
        expectedRevision == Revision ? Result.Success() : Result.Failure(IdentityLinkingErrors.StaleSettings);

    public Result Update(
        bool enabled, string? smsSender, string? emailSender, OtpPolicy otp, TokenPolicy tokens, bool notifySavedCardCharges, DateTimeOffset now,
        SmsLimits? limits = null)
    {
        limits ??= new SmsLimits(MaxSmsPerHour, AllowedCountryCodes);
        var countries = limits.AllowedCountryCodes.Select(c => c.Trim().TrimStart('+')).Where(c => c.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        if (limits.MaxSmsPerHour is < 10 or > 10000 || countries.Length is 0 or > MaxCountryCodes || !countries.All(IsCountryCode))
        {
            return Result.Failure(IdentityLinkingErrors.SmsLimitsInvalid);
        }

        var email = string.IsNullOrWhiteSpace(emailSender) ? null : emailSender.Trim();
        if (email is not null && !IsValidEmail(email))
        {
            return Result.Failure(IdentityLinkingErrors.EmailSenderInvalid);
        }

        if (enabled && email is null)
        {
            return Result.Failure(IdentityLinkingErrors.EmailSenderRequired);
        }

        var sender = string.IsNullOrWhiteSpace(smsSender) ? null : smsSender.Trim();
        if (sender is not null && !IsValidSender(sender))
        {
            return Result.Failure(IdentityLinkingErrors.SenderInvalid);
        }

        if (enabled && sender is null)
        {
            return Result.Failure(IdentityLinkingErrors.SenderRequired);
        }

        if (otp.CodeLength is < 4 or > 8 || otp.CodeLifetimeSeconds is < 60 or > 900 || otp.MaxCodeAttempts is < 3 or > 10
            || otp.ResendCooldownSeconds is < 30 or > 600 || otp.MaxCodesPerPhonePerHour is < 1 or > 20)
        {
            return Result.Failure(IdentityLinkingErrors.OtpPolicyInvalid);
        }

        if (tokens.AccessTokenLifetimeMinutes is < 5 or > 1440 || tokens.RefreshTokenLifetimeDays is < 1 or > 365)
        {
            return Result.Failure(IdentityLinkingErrors.TokenPolicyInvalid);
        }

        Enabled = enabled;
        SmsSender = sender;
        EmailSender = email;
        MaxSmsPerHour = limits.MaxSmsPerHour;
        AllowedCountryCodes = countries;
        CodeLength = otp.CodeLength;
        CodeLifetimeSeconds = otp.CodeLifetimeSeconds;
        MaxCodeAttempts = otp.MaxCodeAttempts;
        ResendCooldownSeconds = otp.ResendCooldownSeconds;
        MaxCodesPerPhonePerHour = otp.MaxCodesPerPhonePerHour;
        AccessTokenLifetimeMinutes = tokens.AccessTokenLifetimeMinutes;
        RefreshTokenLifetimeDays = tokens.RefreshTokenLifetimeDays;
        NotifySavedCardCharges = notifySavedCardCharges;
        UpdatedAt = now;
        Revision++;
        return Result.Success();
    }

    /// <summary>Whether a code may be texted to <paramref name="e164"/>: its country calling code is on the list.</summary>
    public bool AllowsCountry(string e164) =>
        AllowedCountryCodes.Any(code => e164.AsSpan(1).StartsWith(code, StringComparison.Ordinal));

    /// <summary>A country calling code: one to four digits, not starting with 0.</summary>
    public static bool IsCountryCode(string code) => code.Length is >= 1 and <= 4 && code[0] != '0' && code.All(char.IsAsciiDigit);

    /// <summary>One plain address: something, an @, a dotted domain; no spaces, brackets or display name.</summary>
    public static bool IsValidEmail(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return email.Length <= MaxEmailLength && at > 0 && at == email.LastIndexOf('@') && at < email.Length - 3
            && email.IndexOf('.', at) > at + 1 && !email.EndsWith('.')
            && !email.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '<' or '>' or ',' or ';' or '"');
    }

    /// <summary>Brevo's rule: up to 11 letters and digits, or up to 15 digits.</summary>
    public static bool IsValidSender(string sender) =>
        sender.All(char.IsAsciiDigit)
            ? sender.Length is > 0 and <= MaxNumericSenderLength
            : sender.Length is > 0 and <= MaxAlphanumericSenderLength && sender.All(char.IsAsciiLetterOrDigit);
}

public sealed record OtpPolicy(int CodeLength, int CodeLifetimeSeconds, int MaxCodeAttempts, int ResendCooldownSeconds, int MaxCodesPerPhonePerHour);

/// <param name="AllowedCountryCodes">Country calling codes, with or without the <c>+</c>.</param>
public sealed record SmsLimits(int MaxSmsPerHour, IReadOnlyList<string> AllowedCountryCodes);

public sealed record TokenPolicy(int AccessTokenLifetimeMinutes, int RefreshTokenLifetimeDays);
