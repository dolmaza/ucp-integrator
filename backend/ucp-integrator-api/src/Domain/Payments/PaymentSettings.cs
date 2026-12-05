using UcpIntegrator.BuildingBlocks.Domain;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Domain.Payments;

/// <summary>
/// Which payment paths the store offers agents (ADR-0005) and the guardrails of the saved-card path (ADR-0006). A path
/// is advertised only when it is switched on here and the published connector can carry it. One per deployment.
/// </summary>
public sealed class PaymentSettings : AggregateRoot<Guid>
{
    public const int MaxCategories = 50;
    public const int MaxCategoryLength = 100;

    private PaymentSettings(Guid id)
        : base(id)
    {
    }

    /// <summary>For EF Core materialization.</summary>
    private PaymentSettings()
        : base(Guid.Empty)
    {
    }

    /// <summary>(a) The buyer pays on the platform's own payment page. On by default: it needs nothing but the connector.</summary>
    public bool HostedPageEnabled { get; private set; } = true;

    /// <summary>(c) Cash on delivery. On by default.</summary>
    public bool CashOnDeliveryEnabled { get; private set; } = true;

    /// <summary>(b) A wallet token, such as Google Pay, that the platform's PSP accepts. Needs a handler declaration.</summary>
    public bool WalletEnabled { get; private set; }

    public WalletHandler? Wallet { get; private set; }

    /// <summary>(d) A saved card charged with no buyer present. Off by default; an Admin must accept the liability first.</summary>
    public bool SavedCardEnabled { get; private set; }

    public long SavedCardMaxPerOrderMinor { get; private set; }

    public long SavedCardMaxPerDayMinor { get; private set; }

    /// <summary>The product categories a saved card may pay for; empty allows every category.</summary>
    public string[] SavedCardCategories { get; private set; } = [];

    public DateTimeOffset? LiabilityAcceptedAt { get; private set; }

    public string? LiabilityAcceptedBy { get; private set; }

    public int Revision { get; private set; } = 1;

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>What applies before an admin has saved anything; never persisted as such.</summary>
    public static PaymentSettings Defaults() => new();

    public static PaymentSettings Create(DateTimeOffset now) => new(Guid.CreateVersion7()) { UpdatedAt = now, Revision = 0 };

    public bool IsEnabled(PaymentPath path) => path switch
    {
        PaymentPath.HostedPage => HostedPageEnabled,
        PaymentPath.CashOnDelivery => CashOnDeliveryEnabled,
        PaymentPath.WalletToken => WalletEnabled && Wallet is not null,
        PaymentPath.SavedToken => SavedCardEnabled && LiabilityAcceptedAt is not null,
        _ => false,
    };

    public Result EnsureRevision(int expectedRevision) =>
        expectedRevision == Revision ? Result.Success() : Result.Failure(PaymentSettingsErrors.StaleRevision);

    /// <param name="acceptLiability">The Admin saving this accepts the saved-card liability terms (needed once, to enable it).</param>
    /// <param name="actor">Who saves, recorded with the liability acceptance.</param>
    public Result Update(
        bool hostedPage, bool cashOnDelivery, bool wallet, WalletHandler? walletHandler, SavedCardPolicy savedCard, bool acceptLiability, string actor,
        DateTimeOffset now)
    {
        if (wallet && walletHandler is null)
        {
            return Result.Failure(PaymentSettingsErrors.WalletHandlerRequired);
        }

        var categories = savedCard.Categories.Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (categories.Length > MaxCategories || categories.Any(c => c.Length > MaxCategoryLength))
        {
            return Result.Failure(PaymentSettingsErrors.CategoriesInvalid);
        }

        if (savedCard.Enabled)
        {
            if (savedCard.MaxPerOrderMinor <= 0 || savedCard.MaxPerDayMinor < savedCard.MaxPerOrderMinor)
            {
                return Result.Failure(PaymentSettingsErrors.SavedCardLimitsInvalid);
            }

            if (LiabilityAcceptedAt is null && !acceptLiability)
            {
                return Result.Failure(PaymentSettingsErrors.LiabilityNotAccepted);
            }
        }
        else if (savedCard.MaxPerOrderMinor < 0 || savedCard.MaxPerDayMinor < 0)
        {
            return Result.Failure(PaymentSettingsErrors.SavedCardLimitsInvalid);
        }

        if (acceptLiability && LiabilityAcceptedAt is null)
        {
            LiabilityAcceptedAt = now;
            LiabilityAcceptedBy = actor;
        }

        HostedPageEnabled = hostedPage;
        CashOnDeliveryEnabled = cashOnDelivery;
        WalletEnabled = wallet;
        Wallet = walletHandler ?? Wallet;
        SavedCardEnabled = savedCard.Enabled;
        SavedCardMaxPerOrderMinor = savedCard.MaxPerOrderMinor;
        SavedCardMaxPerDayMinor = savedCard.MaxPerDayMinor;
        SavedCardCategories = categories;
        UpdatedAt = now;
        Revision++;
        return Result.Success();
    }

    /// <summary>Whether a saved card may pay for an order of <paramref name="categories"/>; every category must be allowed.</summary>
    public bool AllowsCategories(IEnumerable<string?> categories) =>
        SavedCardCategories.Length == 0
        || categories.All(c => c is not null && SavedCardCategories.Contains(c.Trim(), StringComparer.OrdinalIgnoreCase));
}

/// <summary>The saved-card path's switch and the merchant's own limits on it, on top of the mandate's constraints.</summary>
public sealed record SavedCardPolicy(bool Enabled, long MaxPerOrderMinor, long MaxPerDayMinor, IReadOnlyList<string> Categories);
