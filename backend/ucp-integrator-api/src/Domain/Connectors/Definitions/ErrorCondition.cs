namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>A test on the response body: the JSONPath result compared with <see cref="Value"/> as text.</summary>
public sealed record ErrorCondition
{
    public required string Path { get; init; }

    public ConditionOperator Operator { get; init; } = ConditionOperator.Exists;

    public string? Value { get; init; }
}
