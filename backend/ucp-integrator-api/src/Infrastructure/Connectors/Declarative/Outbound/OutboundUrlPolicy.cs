using UcpIntegrator.Domain.Connectors.Definitions;

namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Outbound;

/// <summary>A connector may only call URLs under its base URL or its explicitly allowed URLs.</summary>
internal static class OutboundUrlPolicy
{
    public static bool IsAllowed(Uri url, ConnectorDefinition definition) =>
        url.Scheme is "https" or "http"
        && string.IsNullOrEmpty(url.UserInfo)
        && new[] { definition.BaseUrl }.Concat(definition.AllowedUrls).Any(prefix => IsUnder(url, prefix));

    private static bool IsUnder(Uri url, string prefix)
    {
        if (!Uri.TryCreate(prefix, UriKind.Absolute, out var root))
        {
            return false;
        }

        if (!string.Equals(url.Scheme, root.Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(url.IdnHost, root.IdnHost, StringComparison.OrdinalIgnoreCase)
            || url.Port != root.Port)
        {
            return false;
        }

        var rootPath = root.AbsolutePath.TrimEnd('/');
        return rootPath.Length == 0
            || url.AbsolutePath.Equals(rootPath, StringComparison.Ordinal)
            || url.AbsolutePath.StartsWith(rootPath + "/", StringComparison.Ordinal);
    }
}
