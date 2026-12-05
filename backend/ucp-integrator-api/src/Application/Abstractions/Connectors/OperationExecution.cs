using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <param name="Output">The mapped response, shaped like the operation's canonical output; null on failure.</param>
/// <param name="Exchange">The HTTP request and response with credentials redacted; null when no request was sent.</param>
public sealed record OperationExecution(JsonNode? Output, OperationFailure? Failure, HttpExchange? Exchange, TimeSpan Duration)
{
    public bool Succeeded => Failure is null;
}
