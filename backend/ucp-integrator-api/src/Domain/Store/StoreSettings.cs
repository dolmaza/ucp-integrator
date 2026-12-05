using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.Store;

/// <summary>The store's presentation and checkout requirements; one per deployment.</summary>
public sealed class StoreSettings : AggregateRoot<Guid>
{
    private StoreSettings(Guid id, StoreProfile profile, BuyerFieldRequirements buyerFields, DateTimeOffset now)
        : base(id)
    {
        Profile = profile;
        BuyerFields = buyerFields;
        UpdatedAt = now;
    }

    /// <summary>For EF Core materialization.</summary>
    private StoreSettings()
        : base(Guid.Empty)
    {
        Profile = StoreProfile.Default;
        BuyerFields = BuyerFieldRequirements.Default;
    }

    public StoreProfile Profile { get; private set; }

    public BuyerFieldRequirements BuyerFields { get; private set; }

    public int Revision { get; private set; } = 1;

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>What applies before an admin has saved anything; never persisted as such.</summary>
    public static StoreSettings Defaults() => new(Guid.Empty, StoreProfile.Default, BuyerFieldRequirements.Default, DateTimeOffset.MinValue);

    public static Result<StoreSettings> Create(StoreProfile profile, BuyerFieldRequirements buyerFields, DateTimeOffset now)
    {
        var normalized = Normalize(profile);
        return normalized.IsFailure
            ? Result.Failure<StoreSettings>(normalized.Error)
            : new StoreSettings(Guid.CreateVersion7(), normalized.Value, buyerFields, now);
    }

    public Result EnsureRevision(int expectedRevision) =>
        expectedRevision == Revision ? Result.Success() : Result.Failure(StoreSettingsErrors.StaleRevision);

    public Result Update(StoreProfile profile, BuyerFieldRequirements buyerFields, DateTimeOffset now)
    {
        var normalized = Normalize(profile);
        if (normalized.IsFailure)
        {
            return normalized;
        }

        Profile = normalized.Value;
        BuyerFields = buyerFields;
        UpdatedAt = now;
        Revision++;
        return Result.Success();
    }

    private static Result<StoreProfile> Normalize(StoreProfile profile)
    {
        var name = profile.Name.Trim();
        if (name.Length is 0 or > StoreProfile.MaxNameLength)
        {
            return StoreSettingsErrors.NameRequired;
        }

        var currency = profile.Currency.Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper))
        {
            return StoreSettingsErrors.CurrencyInvalid;
        }

        string?[] urls = [profile.StorefrontUrl, profile.TermsUrl, profile.PrivacyUrl];
        if (urls.Any(u => !IsAbsoluteWebUrl(u)))
        {
            return StoreSettingsErrors.UrlInvalid;
        }

        return new StoreProfile(name, currency, Blank(profile.StorefrontUrl), Blank(profile.TermsUrl), Blank(profile.PrivacyUrl));
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsAbsoluteWebUrl(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || (value.Trim().Length <= StoreProfile.MaxUrlLength
            && Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && string.IsNullOrEmpty(uri.UserInfo));
}
