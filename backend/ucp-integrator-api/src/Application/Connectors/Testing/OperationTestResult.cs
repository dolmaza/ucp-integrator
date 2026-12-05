using System.Text.Json.Nodes;
using UcpIntegrator.Application.Abstractions.Connectors;

namespace UcpIntegrator.Application.Connectors.Testing;

public sealed record OperationTestResult(
    string OperationKey,
    bool Passed,
    JsonNode? Input,
    JsonNode? Output,
    OperationFailure? Failure,
    HttpExchange? Exchange,
    long DurationMs);
