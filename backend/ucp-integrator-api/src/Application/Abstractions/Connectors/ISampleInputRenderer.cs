using System.Text.Json.Nodes;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <summary>Renders a sample-input template (Scriban over JSON) with the results of earlier operations.</summary>
public interface ISampleInputRenderer
{
    /// <param name="results">Earlier outputs by template name (<c>cart_create</c>).</param>
    Result<JsonObject> Render(string template, IReadOnlyDictionary<string, JsonNode> results, CancellationToken cancellationToken);
}
