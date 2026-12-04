namespace UcpIntegrator.Application.Abstractions.Connectors;

public sealed record HttpExchange(HttpRequestRecord Request, HttpResponseRecord? Response);
