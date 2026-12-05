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

    public int CodeLength { get; private set; } = 6;

    public int CodeLifetimeSeconds { get; private set; } = 300;

    /// <summary>Wrong codes one sign-in may enter before it is closed.</summary>
    public int MaxCodeAttempts { get; private set; } = 5;

    public int ResendCooldownSeconds { get; private set; } = 60;

    /// <summary>Codes sent to one phone in an hour, across sign-ins; also how many wrong codes lock it out for that hour.</summary>
    public int MaxCodesPerPhonePerHour { get; private set; } = 5;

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

    public Result Update(bool enabled, string? smsSender, OtpPolicy otp, TokenPolicy tokens, bool notifySavedCardCharges, DateTimeOffset now)
    {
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

    /// <summary>Brevo's rule: up to 11 letters and digits, or up to 15 digits.</summary>
    public static bool IsValidSender(string sender) =>
        sender.All(char.IsAsciiDigit)
            ? sender.Length is > 0 and <= MaxNumericSenderLength
            : sender.Length is > 0 and <= MaxAlphanumericSenderLength && sender.All(char.IsAsciiLetterOrDigit);
}

public sealed record OtpPolicy(int CodeLength, int CodeLifetimeSeconds, int MaxCodeAttempts, int ResendCooldownSeconds, int MaxCodesPerPhonePerHour);

public sealed record TokenPolicy(int AccessTokenLifetimeMinutes, int RefreshTokenLifetimeDays);
