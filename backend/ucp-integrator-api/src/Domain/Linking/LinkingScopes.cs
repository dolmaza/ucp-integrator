namespace UcpIntegrator.Domain.Linking;

/// <summary>
/// The OAuth scopes a linked identity can carry (identity linking, Scopes). <see cref="CheckoutManage"/> lets the agent
/// act for the buyer in checkouts: their details, saved addresses and saved cards. Nothing is gated by a scope: guest
/// checkout always works (ADR-0008), so the business profile's <c>config.scopes</c> stays empty.
/// </summary>
public static class LinkingScopes
{
    public const string CheckoutManage = "dev.ucp.shopping.checkout:manage";

    public static IReadOnlyList<string> Supported { get; } = [CheckoutManage];

    /// <summary>Splits an OAuth <c>scope</c> parameter; null when it names a scope this store does not offer.</summary>
    public static IReadOnlyList<string>? Parse(string? scope)
    {
        var requested = (scope ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return requested.All(s => Supported.Contains(s, StringComparer.Ordinal)) ? requested : null;
    }

    public static string Join(IEnumerable<string> scopes) => string.Join(' ', scopes);
}
