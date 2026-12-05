namespace UcpIntegrator.Application.Abstractions.Connectors;

public sealed record HttpRequestRecord(string Method, string Url, IReadOnlyDictionary<string, string> Headers, string? Body);
