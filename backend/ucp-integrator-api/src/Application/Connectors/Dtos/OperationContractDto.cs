using System.Text.Json.Nodes;
using UcpIntegrator.Domain.Connectors.Operations;

namespace UcpIntegrator.Application.Connectors.Dtos;

/// <param name="ResultName">How later sample inputs refer to this operation's output: <c>results.&lt;ResultName&gt;</c>.</param>
public sealed record OperationContractDto(
    string Key,
    CommercePort Port,
    bool Required,
    bool ChangesPlatformState,
    string ResultName,
    JsonNode InputSchema,
    JsonNode OutputSchema,
    string DefaultSampleInput);
