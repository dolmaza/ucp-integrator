using Microsoft.AspNetCore.Http.Features;
using UcpIntegrator.Application.Ucp.Signatures;

namespace UcpIntegrator.Api.Ucp;

/// <summary>The request as RFC 9421 sees it: the target exactly as received, the headers, the raw body.</summary>
internal static class HttpMessageViews
{
    /// <param name="publicBaseUrl">
    /// The gateway's configured public origin. When set, <c>@authority</c> and <c>@scheme</c> are its own and not the
    /// request's <c>Host</c> (security review L1): a request signed for another host does not verify here, whatever
    /// <c>Host</c> it is sent with.
    /// </param>
    public static HttpMessageView From(HttpRequest request, ReadOnlyMemory<byte> body, string? publicBaseUrl)
    {
        var pinned = Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var origin) ? origin : null;
        var (path, query) = Target(request);
        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in request.Headers)
        {
            headers[name] = [.. values.Where(v => v is not null).Select(v => v!)];
        }

        return new HttpMessageView
        {
            Method = request.Method,
            Scheme = pinned?.Scheme ?? request.Scheme,
            Authority = pinned is null
                ? Authority(request)
                : pinned.IsDefaultPort ? pinned.Host.ToLowerInvariant() : $"{pinned.Host.ToLowerInvariant()}:{pinned.Port}",
            Path = path,
            Query = query,
            Headers = headers,
            Body = body,
        };
    }

    /// <summary>The raw request target split at <c>?</c>, so <c>@path</c> and <c>@query</c> keep the client's encoding.</summary>
    private static (string Path, string? Query) Target(HttpRequest request)
    {
        var raw = request.HttpContext.Features.Get<IHttpRequestFeature>()?.RawTarget;
        if (raw is not { Length: > 0 } || raw[0] != '/')
        {
            var query = request.QueryString.HasValue ? request.QueryString.Value![1..] : null;
            return ((request.PathBase + request.Path).ToUriComponent(), query);
        }

        var mark = raw.IndexOf('?', StringComparison.Ordinal);
        return mark < 0 ? (raw, null) : (raw[..mark], raw[(mark + 1)..]);
    }

    /// <summary>Host and port, lower case, the scheme's default port left out (RFC 9421 §2.2.3).</summary>
    private static string Authority(HttpRequest request)
    {
        var host = request.Host;
        var name = (host.Host ?? string.Empty).ToLowerInvariant();
        var defaultPort = string.Equals(request.Scheme, "https", StringComparison.OrdinalIgnoreCase) ? 443 : 80;
        return host.Port is { } port && port != defaultPort ? $"{name}:{port}" : name;
    }
}
