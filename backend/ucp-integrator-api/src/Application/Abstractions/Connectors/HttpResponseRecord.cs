namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <param name="BodyTruncated">The body was longer than the trace keeps; mapping still saw all of it.</param>
public sealed record HttpResponseRecord(int Status, IReadOnlyDictionary<string, string> Headers, string? Body, bool BodyTruncated);
