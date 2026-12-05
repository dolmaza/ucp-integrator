namespace UcpIntegrator.Infrastructure.Connectors.Declarative.Requests;

internal sealed record PreparedRequest(HttpMethod Method, Uri Url, IReadOnlyList<KeyValuePair<string, string>> Headers, string? Body);
