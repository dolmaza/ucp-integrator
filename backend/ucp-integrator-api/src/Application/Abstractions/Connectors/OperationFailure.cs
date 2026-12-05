namespace UcpIntegrator.Application.Abstractions.Connectors;

/// <param name="Code">A canonical error code (camelCase) for <see cref="FailureStage.Platform"/>, otherwise a stage-specific code.</param>
public sealed record OperationFailure(FailureStage Stage, string Code, string Message);
