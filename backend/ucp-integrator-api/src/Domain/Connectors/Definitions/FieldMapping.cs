namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>
/// Maps part of a platform response onto a canonical field. A node has exactly one shape:
/// <list type="bullet">
/// <item><b>value</b> — <see cref="Path"/> (JSONPath, <c>$</c> is the current item) and/or a Scriban <see cref="Template"/> that sees it as <c>value</c>;</item>
/// <item><b>object</b> — <see cref="Fields"/>, optionally scoped to the node <see cref="Path"/> selects;</item>
/// <item><b>list</b> — <see cref="Items"/> applied to each node <see cref="Path"/> selects.</item>
/// </list>
/// </summary>
public sealed record FieldMapping
{
    public string? Path { get; init; }

    public string? Template { get; init; }

    public IReadOnlyDictionary<string, FieldMapping>? Fields { get; init; }

    public FieldMapping? Items { get; init; }

    public FieldMappingShape DetermineShape() => (Fields, Items) switch
    {
        (not null, null) => FieldMappingShape.Fields,
        (null, not null) => FieldMappingShape.List,
        (null, null) => FieldMappingShape.Value,
        _ => FieldMappingShape.Ambiguous,
    };
}
