using UcpIntegrator.Domain.Connectors.Manifest;

namespace UcpIntegrator.Domain.Connectors.Definitions;

/// <summary>The declarative description of how to talk to the platform (ADR-0001). Immutable once published.</summary>
public sealed record ConnectorDefinition
{
    public const int DefaultTimeoutSeconds = 10;

    public static readonly ConnectorDefinition Empty = new() { BaseUrl = "https://store.example" };

    public required string BaseUrl { get; init; }

    /// <summary>Further URL prefixes the connector may call, such as an OAuth token endpoint on another host.</summary>
    public IReadOnlyList<string> AllowedUrls { get; init; } = [];

    public ConnectorAuth Auth { get; init; } = ConnectorAuth.None;

    public IReadOnlyDictionary<string, string> Headers { get; init; } = new Dictionary<string, string>();

    /// <summary>Constants templates can read as <c>vars.name</c> (currency, locale, store id).</summary>
    public IReadOnlyDictionary<string, string> Variables { get; init; } = new Dictionary<string, string>();

    public IReadOnlyList<PaymentPath> PaymentPaths { get; init; } = [];

    public IReadOnlyDictionary<string, OperationDefinition> Operations { get; init; } = new Dictionary<string, OperationDefinition>();

    /// <summary>
    /// Per operation, the test input as a Scriban template of JSON; it can read what earlier operations of the
    /// run returned as <c>results.cart_create</c> (dots become underscores).
    /// </summary>
    public IReadOnlyDictionary<string, string> SampleInputs { get; init; } = new Dictionary<string, string>();

    public int TimeoutSeconds { get; init; } = DefaultTimeoutSeconds;

    public ConnectorManifest DeriveManifest() => ConnectorManifest.From(this);

    public IReadOnlyList<DefinitionProblem> FindProblems() => DefinitionRules.Check(this);
}
