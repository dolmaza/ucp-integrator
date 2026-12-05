namespace UcpIntegrator.Application.Ucp.Signatures;

/// <summary>
/// What RFC 9421 signs over: the parts of a request (or the status of a response), its header fields keyed
/// case-insensitively, and the raw body bytes as received.
/// </summary>
public sealed record HttpMessageView
{
    public string? Method { get; init; }

    public string? Scheme { get; init; }

    /// <summary>Host and port as the target URI has them, lower case, the default port left out.</summary>
    public string? Authority { get; init; }

    /// <summary>The absolute path as received, still percent-encoded.</summary>
    public string? Path { get; init; }

    /// <summary>The query without its leading <c>?</c>; null when the target has none.</summary>
    public string? Query { get; init; }

    public int? Status { get; init; }

    public required IReadOnlyDictionary<string, IReadOnlyList<string>> Headers { get; init; }

    public ReadOnlyMemory<byte> Body { get; init; }

    public bool HasBody => !Body.IsEmpty;

    public string? Header(string name)
    {
        if (!Headers.TryGetValue(name, out var values) || values.Count == 0)
        {
            return null;
        }

        return string.Join(", ", values.Select(v => v.Trim(' ', '\t')));
    }
}
