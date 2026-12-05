using System.Globalization;

namespace UcpIntegrator.Application.Ucp.Negotiation;

/// <summary>
/// Namespace authority binding (overview, Authority Binding): a <c>schema</c> URL's host, labels reversed, must
/// equal the entity's reverse-domain name or be a label-aligned prefix of it.
/// </summary>
public static class AuthorityBinding
{
    private static readonly IdnMapping Idn = new();

    public static bool IsValid(string name, string? schemaUrl)
    {
        if (schemaUrl is null || !Uri.TryCreate(schemaUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || uri.HostNameType != UriHostNameType.Dns)
        {
            return false;
        }

        string host;
        try
        {
            host = Idn.GetAscii(uri.IdnHost.TrimEnd('.')).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return false;
        }

        var labels = host.Split('.');
        if (labels.Length < 2)
        {
            return false;
        }

        var authority = string.Join('.', labels.Reverse());
        return string.Equals(name, authority, StringComparison.Ordinal)
               || name.StartsWith(authority + ".", StringComparison.Ordinal);
    }
}
