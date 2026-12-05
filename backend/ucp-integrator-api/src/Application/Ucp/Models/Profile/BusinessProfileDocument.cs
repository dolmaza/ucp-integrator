using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ucp.Models.Profile;

/// <summary>The document served at <c>/.well-known/ucp</c>; <see cref="Keys"/> doubles as an RFC 7517 JWK Set.</summary>
public sealed record BusinessProfileDocument(ProfileMetadata Ucp, IReadOnlyList<JsonObject> Keys);
