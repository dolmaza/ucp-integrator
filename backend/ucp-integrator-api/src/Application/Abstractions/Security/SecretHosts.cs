using System.Text.RegularExpressions;

namespace UcpIntegrator.Application.Abstractions.Security;

/// <summary>
/// The hosts a secret is bound to. A connector's base URL and its secret reference are both chosen by whoever edits
/// the connector, so without a binding that person could point a draft at their own server and have any secret sent
/// there. An entry is a host (<c>shop.example</c>, any port) or a host and port (<c>shop.example:8443</c>).
/// </summary>
public static partial class SecretHosts
{
    public const int MaxHosts = 10;

    /// <returns>The entry in the form entries are stored and compared in, or null when it is not a host.</returns>
    public static string? Normalize(string? entry)
    {
        var text = entry?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 255 || !Allowed().IsMatch(text)
            || !Uri.TryCreate("https://" + text, UriKind.Absolute, out var url)
            || url.PathAndQuery != "/" || !string.IsNullOrEmpty(url.UserInfo) || !string.IsNullOrEmpty(url.Fragment))
        {
            return null;
        }

        return ExplicitPort().IsMatch(text) ? Key(url.IdnHost, url.Port) : Key(url.IdnHost, port: null);
    }

    public static bool Allow(IReadOnlyList<string> hosts, Uri destination)
    {
        if (!destination.IsAbsoluteUri || destination.Scheme is not ("https" or "http"))
        {
            return false;
        }

        var anyPort = Key(destination.IdnHost, port: null);
        var thisPort = Key(destination.IdnHost, destination.Port);
        return hosts.Any(h => string.Equals(h, anyPort, StringComparison.Ordinal) || string.Equals(h, thisPort, StringComparison.Ordinal));
    }

    private static string Key(string host, int? port) =>
        port is { } p ? $"{host.ToLowerInvariant()}:{p.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : host.ToLowerInvariant();

    /// <summary>Letters, digits, dots and dashes, or a bracketed IPv6 literal; then an optional port. No scheme, path or wildcard.</summary>
    [GeneratedRegex(@"^(?:[A-Za-z0-9\p{L}\p{N}.-]+|\[[0-9A-Fa-f:.]+\])(?::\d{1,5})?$")]
    private static partial Regex Allowed();

    [GeneratedRegex(@":\d{1,5}$")]
    private static partial Regex ExplicitPort();
}
