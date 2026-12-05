using System.Text.Json.Serialization;

namespace UcpIntegrator.Application.Ucp.Models.Profile;

/// <param name="Extends">The parent capabilities of an extension; empty for a root capability.</param>
public sealed record CapabilityDeclaration(
    string Version,
    string Spec,
    string Schema,
    [property: JsonIgnore] IReadOnlyList<string> Extends)
{
    [JsonIgnore]
    public bool IsExtension => Extends.Count > 0;

    /// <summary>The wire form: absent for a root capability, a string for one parent, an array for several.</summary>
    [JsonPropertyName("extends")]
    public object? ExtendsOnWire => Extends.Count switch
    {
        0 => null,
        1 => Extends[0],
        _ => Extends,
    };
}
