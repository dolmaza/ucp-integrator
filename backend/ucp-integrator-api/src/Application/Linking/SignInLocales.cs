namespace UcpIntegrator.Application.Linking;

/// <summary>The languages the hosted sign-in pages speak.</summary>
public static class SignInLocales
{
    public const string English = "en";
    public const string Georgian = "ka";

    public static IReadOnlyList<string> Supported { get; } = [English, Georgian];

    /// <summary>The first supported language of an OAuth <c>ui_locales</c> list (space-separated BCP 47 tags), else English.</summary>
    public static string Pick(string? uiLocales) =>
        (uiLocales ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(tag => tag.Split('-')[0].ToLowerInvariant())
            .FirstOrDefault(tag => Supported.Contains(tag)) ?? English;

    public static string? Normalize(string? locale) => locale is not null && Supported.Contains(locale) ? locale : null;
}
