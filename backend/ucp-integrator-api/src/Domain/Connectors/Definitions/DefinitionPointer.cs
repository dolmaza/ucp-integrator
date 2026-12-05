namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>Builds RFC 6901 JSON Pointers; the definition is serialised with camelCase member names.</summary>
public static class DefinitionPointer
{
    public static string Of(params IEnumerable<string> segments) =>
        string.Concat(segments.Select(s => "/" + s.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal)));
}
