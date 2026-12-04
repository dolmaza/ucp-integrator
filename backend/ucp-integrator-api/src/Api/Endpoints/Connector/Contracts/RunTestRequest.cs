namespace UcpIntegrator.Api.Endpoints.Connector.Contracts;

/// <param name="OperationKey">Test just this operation; omit for a full run.</param>
public sealed record RunTestRequest(string? OperationKey);
