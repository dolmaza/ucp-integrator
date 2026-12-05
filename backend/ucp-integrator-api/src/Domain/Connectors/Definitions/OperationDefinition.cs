namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>
/// One platform call. <see cref="Path"/>, query, header and body values are Scriban templates that see the
/// canonical <c>input</c> and the connector <c>vars</c>; the body renders to JSON.
/// </summary>
public sealed record OperationDefinition
{
    public string Method { get; init; } = "GET";

    public required string Path { get; init; }

    public IReadOnlyDictionary<string, string> Query { get; init; } = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    public string? Body { get; init; }

    public required FieldMapping Response { get; init; }

    public IReadOnlyList<ErrorRule> Errors { get; init; } = [];

    public int? TimeoutSeconds { get; init; }
}
